"""Generate a complete static PuTTY command; credentials arrive only via hidden TTY/anonymous pipes."""
import re
import shlex
from release_common import repository,version


def trusted_command(repo,commit,bootstrap_sha,tag,archive_sha,root,renderer_id=None):
    if repository(repo)!="s0nkate/bom-renderer-deploy":
        raise ValueError("Only the private deployment repository may be used by the VPS token.")
    version(tag)
    if not re.fullmatch(r"[a-f0-9]{40}",commit) or not all(re.fullmatch(r"[a-f0-9]{64}",v) for v in [bootstrap_sha,archive_sha]):
        raise ValueError("Immutable commit and trusted SHA256 values required.")
    if not re.fullmatch(r"/(?:workspace|opt|srv)/[A-Za-z0-9_-]+",root):
        raise ValueError("Unsafe installation root.")
    if renderer_id is not None and renderer_id and not re.fullmatch(r"[A-Za-z0-9_-]{1,32}",renderer_id):
        raise ValueError("Invalid renderer ID.")
    identity_arg = " --renderer-id " + shlex.quote(renderer_id) if renderer_id is not None else ""
    url="https://api.github.com/repos/"+repo+"/contents/bootstrap.sh?ref="+commit
    # curl is provisioned only if missing, before reading any GitHub credential.
    provision=('if ! command -v curl >/dev/null; then '
      's=$SECONDS; while lslocks -n -o PATH | grep -Eq "^/var/(lib/dpkg/|lib/apt/lists/|cache/apt/archives/)"; do '
      '((SECONDS-s<900)) || exit 1; sleep 2; done; '
      '[[ -z "$(dpkg --audit)" ]] || exit 1; apt-get -o DPkg::Lock::Timeout=900 update; '
      'p=$(apt-get -s install --no-install-recommends curl); '
      '! grep -Eq "^(Inst|Remv|Conf) (nvidia-|libnvidia-|cuda-drivers|linux-(image|headers|modules|kvm|generic))" <<< "$p" || exit 1; '
      'apt-get -o DPkg::Lock::Timeout=900 install -y --no-install-recommends curl; fi; ')
    body=('set +x; set +a; set -euo pipefail; umask 077; '+provision+
      'd=$(mktemp -d /tmp/bom-private.XXXXXXXX); '
      'trap \'unset tok; rm -f -- "$d/bootstrap.sh"; rmdir -- "$d"\' EXIT; '
      'IFS= read -r -s -p "GitHub fine-grained PAT (deploy repo only, Contents read): " tok </dev/tty; '
      'printf "\\n" >/dev/tty; [[ "$tok" =~ ^github_pat_[A-Za-z0-9_]{20,501}$ ]] || exit 1; '
      'c=$(curl -q -fsS --proto "=https" --tlsv1.2 --header @/dev/fd/4 -o "$d/bootstrap.sh" -w "%{http_code}" "'+url+'" '
      '4< <(printf "Authorization: Bearer %s\\nAccept: application/vnd.github.raw+json\\nX-GitHub-Api-Version: 2026-03-10\\n" "$tok")); '
      '[[ "$c" == 200 ]] || exit 1; printf "%s  %s\\n" "'+bootstrap_sha+'" "$d/bootstrap.sh" | sha256sum -c -; '
      'exec 3< <(printf "%s" "$tok"); unset tok; '
      'bash "$d/bootstrap.sh" --token-fd 3 --repository "'+repo+'" --version "'+tag+
      '" --archive-sha256 "'+archive_sha+'" --root "'+root+'"'+identity_arg+'; exec 3<&-')
    return '$( [ "$(id -u)" = 0 ] || printf sudo ) bash -c '+shlex.quote(body)
