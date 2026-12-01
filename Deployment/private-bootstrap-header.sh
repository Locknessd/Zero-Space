#!/usr/bin/env bash
# Private bootstrap. Verify its pinned commit and SHA256 before execution.
set +x
set -Eeuo pipefail
umask 077
unset GH_TOKEN GITHUB_TOKEN BOM_GITHUB_TOKEN
[[ "$(uname -s):$(uname -m)" == Linux:x86_64 ]] || { echo 'Requires Linux x86_64.' >&2; exit 2; }
(( EUID == 0 )) || { echo 'Run the verified bootstrap as root or using sudo.' >&2; exit 2; }
. /etc/os-release
[[ "$ID:$VERSION_ID" == ubuntu:22.04 || "$ID:$VERSION_ID" == ubuntu:24.04 ]] || exit 2
if ! command -v python3 >/dev/null; then
  limit="${BOM_APT_LOCK_TIMEOUT_SECONDS:-900}"
  [[ "$limit" =~ ^[0-9]+$ && "$limit" -ge 1 && "$limit" -le 7200 ]] || exit 2
  started=$SECONDS
  while lslocks -n -o PATH | grep -Eq '^/var/(lib/dpkg/|lib/apt/lists/|cache/apt/archives/)'; do
    (( SECONDS-started < limit )) || { echo 'APT lock timeout; no process killed.' >&2; exit 1; }
    sleep 2
  done
  audit="$(LC_ALL=C dpkg --audit)" || exit 1
  [[ -z "$audit" ]] || { echo 'Pending dpkg/DKMS state; provider repair required.' >&2; exit 1; }
  apt-get -o DPkg::Lock::Timeout="$limit" update
  plan="$(apt-get -s install --no-install-recommends python3)"
  if grep -Eq '^(Inst|Remv|Conf) (nvidia-|libnvidia-|cuda-drivers|linux-(image|headers|modules|kvm|generic))' <<< "$plan"; then
    echo 'Driver/kernel changes refused.' >&2; exit 1
  fi
  apt-get -o DPkg::Lock::Timeout="$limit" install -y --no-install-recommends python3
fi
python3 - "$@" <<'BOM_PRIVATE_PYTHON'
