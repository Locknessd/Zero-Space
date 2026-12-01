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
"""Read-only GitHub REST downloads; credentials are confined to one repository/API origin."""
import hashlib
import json
from pathlib import Path
import re
import time
import urllib.error
import urllib.parse
import urllib.request

REPOSITORY = "s0nkate/bom-renderer-deploy"
API = "https://api.github.com/repos/" + REPOSITORY
CDN = {"release-assets.githubusercontent.com", "objects.githubusercontent.com", "github-releases.githubusercontent.com"}
VERSION = "2026-03-10"


class DownloadError(RuntimeError):
    pass


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, response, code, message, headers, target):
        return None


class PrivateDownloads:
    def __init__(self, token, opener=None):
        if not re.fullmatch(r"github_pat_[A-Za-z0-9_]{20,501}", token):
            raise DownloadError("Use a fine-grained PAT for bom-renderer-deploy only; Contents read, Metadata read.")
        self.token = token
        self.opener = opener or urllib.request.build_opener(NoRedirect())

    def close(self):
        self.token = None  # Drop credentials before any runtime/service subprocess is started.

    def request(self, url, *, accept="application/vnd.github+json", offset=0, authenticated=False):
        parsed = urllib.parse.urlsplit(url)
        if parsed.scheme != "https" or parsed.username or parsed.password or parsed.port not in (None,443):
            raise DownloadError("Unsafe download destination refused.")
        headers = {"Accept":accept, "User-Agent":"BOM-Private-Deploy", "Accept-Encoding":"identity"}
        if authenticated:
            if any(p in {".",".."} for p in urllib.parse.unquote(parsed.path).split("/")) or \
                    parsed.hostname != "api.github.com" or not (parsed.path == "/repos/"+REPOSITORY or
                    parsed.path.startswith("/repos/"+REPOSITORY+"/")) or not self.token:
                raise DownloadError("Authorization is confined to the private deployment repository API.")
            headers.update(Authorization="Bearer "+self.token, **{"X-GitHub-Api-Version":VERSION})
        elif parsed.hostname not in CDN:
            raise DownloadError("Unexpected asset redirect host refused; credentials were not forwarded.")
        if offset:
            headers["Range"] = "bytes="+str(offset)+"-"
        return self.opener.open(urllib.request.Request(url,headers=headers,method="GET"),timeout=60)

    def metadata(self, suffix=""):
        try:
            with self.request(API+suffix,authenticated=True) as response:
                if response.status != 200:
                    raise DownloadError("Unexpected GitHub metadata response.")
                return json.load(response)
        except urllib.error.HTTPError as error:
            code=error.code
            error.close()
            raise DownloadError("GitHub read failed (HTTP%d); check repository selection, token expiry and read permission."%code) from None
        except (urllib.error.URLError,ValueError):
            raise DownloadError("GitHub metadata request failed; no credential or response body logged.") from None

    def verify_repository(self):
        repo=self.metadata()
        if repo.get("private") is not True or repo.get("full_name","").lower()!=REPOSITORY:
            raise DownloadError("PRIVATE deployment repository identity required; download refused.")

    def release_asset(self, tag, name):
        if not re.fullmatch(r"v\d{4}\.\d{2}\.\d{2}\.\d+",tag):
            raise DownloadError("Invalid exact release version.")
        release=self.metadata("/releases/tags/"+tag)
        if release.get("tag_name")!=tag or release.get("draft"):
            raise DownloadError("Exact published private release required.")
        matches=[a for a in release.get("assets",[]) if a.get("name")==name and a.get("state")=="uploaded"]
        if len(matches)!=1 or not isinstance(matches[0].get("id"),int) or not matches[0].get("size",0)>0:
            raise DownloadError("Required private release asset is missing or ambiguous.")
        return matches[0]

    def binary(self, asset_id, offset=0):
        url=API+"/releases/assets/"+str(int(asset_id))
        for _ in range(5):
            authenticated=urllib.parse.urlsplit(url).hostname=="api.github.com"
            try:
                return self.request(url,accept="application/octet-stream",offset=offset,authenticated=authenticated)
            except urllib.error.HTTPError as error:
                status=error.code
                target=error.headers.get("Location")
                error.close()
                if status not in (301,302,303,307,308) or not target:
                    raise DownloadError("Private asset request failed (HTTP%d); retry with a valid read-only token."%status) from None
                # Never forward headers/cookies. Redirected requests are newly constructed and anonymous.
                parsed=urllib.parse.urlsplit(target)
                if parsed.scheme!="https" or parsed.hostname not in CDN or parsed.username or parsed.password:
                    raise DownloadError("Unapproved asset redirect refused.")
                url=target
        raise DownloadError("Too many asset redirects.")

    def download(self, asset, cache, expected):
        cache=Path(cache)
        partial=cache.with_name(cache.name+".partial")
        if not re.fullmatch(r"[a-f0-9]{64}",expected) or cache.is_symlink() or partial.is_symlink():
            raise DownloadError("Unsafe cache/hash refused.")
        if cache.is_file() and digest(cache)==expected:
            return cache
        cache.parent.mkdir(parents=True,exist_ok=True,mode=0o700)
        size=asset["size"]
        for attempt in range(4):
            offset=partial.stat().st_size if partial.is_file() else 0
            if offset==size and digest(partial)==expected:
                partial.replace(cache)
                return cache
            if offset>=size:
                partial.rename(partial.with_name(partial.name+".rejected-"+str(time.time_ns())))
                offset=0
            try:
                with self.binary(asset["id"],offset) as response:
                    if response.status not in (200,206):
                        raise DownloadError("Unexpected asset download response.")
                    if response.status==206:
                        span=response.headers.get("Content-Range","")
                        if not span.startswith("bytes %d-"%offset) or not span.endswith("/%d"%size):
                            raise DownloadError("Invalid resumed byte range.")
                    else:
                        offset=0  # Server ignored Range: replace partial rather than append duplicated bytes.
                    with partial.open("ab" if offset else "wb") as output:
                        written=offset
                        while True:
                            block=response.read(1024*1024)
                            if not block:
                                break
                            written+=len(block)
                            if written>size:
                                raise DownloadError("Asset exceeds its authenticated metadata size.")
                            output.write(block)
                if partial.stat().st_size!=size or digest(partial)!=expected:
                    raise DownloadError("Private asset size/SHA256 mismatch; runtime was not started.")
                partial.replace(cache)
                return cache
            except (OSError,urllib.error.URLError):
                if attempt==3:
                    raise DownloadError("Asset transport interrupted; partial cache retained, credentials not saved.") from None
                time.sleep(min(2**attempt,8))
        raise DownloadError("Asset download failed.")


def digest(path):
    result=hashlib.sha256()
    with Path(path).open("rb") as source:
        for block in iter(lambda:source.read(1024*1024),b""):
            result.update(block)
    return result.hexdigest()
"""Embedded installer entry: only downloaded runtime/tools execute after credentials are discarded."""
def bootstrap_main():
    import argparse
    import getpass
    import os
    import stat
    import sys
    import tempfile
    import zipfile
    parser=argparse.ArgumentParser()
    parser.add_argument("--repository",default=REPOSITORY,choices=[REPOSITORY])
    parser.add_argument("--version",required=True)
    parser.add_argument("--archive-sha256",required=True)
    parser.add_argument("--root",default="/workspace/bom-renderer")
    parser.add_argument("--token-fd",type=int)
    parser.add_argument("--takeover-existing",action="store_true")
    parser.add_argument("--renderer-id")
    args=parser.parse_args()
    if not re.fullmatch(r"/(?:workspace|opt|srv)/[A-Za-z0-9_-]+",args.root):
        raise DownloadError("Use a dedicated safe renderer installation root.")
    if args.renderer_id is not None and args.renderer_id and not re.fullmatch(r"[A-Za-z0-9_-]{1,32}",args.renderer_id):
        raise DownloadError("Invalid renderer ID.")
    if args.token_fd is not None:
        if not 3<=args.token_fd<=1024:
            raise DownloadError("Invalid credential pipe descriptor.")
        with os.fdopen(args.token_fd,"r") as credential:
            token=credential.read(513)
    else:
        token=getpass.getpass("Fine-grained GitHub token (deploy repo only, Contents read): ")
    client=None
    try:
        client=PrivateDownloads(token)
        del token
        print("[01] Authenticating private deployment repository.",flush=True)
        client.verify_repository()
        asset=client.release_asset(args.version,"BomRenderer-Linux-x86_64.zip")
        for suffix in [".downloads",".releases",".shared"]:
            directory=Path(args.root+suffix)
            if directory.is_symlink():
                raise DownloadError("Managed sibling directory must not be a symlink.")
            directory.mkdir(parents=True,exist_ok=True,mode=0o700)
        cache=Path(args.root+".downloads")/(args.version+"-"+args.archive_sha256+".zip")
        print("[03] Downloading exact private release via authenticated REST API.",flush=True)
        client.download(asset,cache,args.archive_sha256)
    finally:
        if client:
            client.close()
        token=None
        for key in ["GH_TOKEN","GITHUB_TOKEN","BOM_GITHUB_TOKEN"]:
            os.environ.pop(key,None)
    print("[04] Archive SHA256 verified; GitHub credentials discarded before setup.",flush=True)
    stage=Path(tempfile.mkdtemp(prefix=args.version+".",dir=args.root+".releases")).resolve()
    with zipfile.ZipFile(cache) as archive:
        if sum(item.file_size for item in archive.infolist())>32*1024**3:
            raise DownloadError("Oversized archive refused.")
        seen=set()
        for item in archive.infolist():
            path=Path(item.filename)
            canonical=item.filename.casefold()
            if path.is_absolute() or ".." in path.parts or "\\" in item.filename or ":" in item.filename or \
                    canonical in seen or stat.S_ISLNK(item.external_attr>>16):
                raise DownloadError("Unsafe or duplicate archive entry.")
            seen.add(canonical)
        archive.extractall(stage)
    manifest=json.loads((stage/"build-manifest.json").read_text())
    expected={"build-manifest.json"}
    for item in manifest["files"]:
        file=stage/item["path"]
        if not file.is_file() or file.is_symlink() or stage not in file.resolve().parents or digest(file)!=item["sha256"]:
            raise DownloadError("Runtime file integrity failed.")
        expected.add(item["path"])
        file.chmod(0o755 if item.get("executable") else 0o644)
    if {p.relative_to(stage).as_posix() for p in stage.rglob("*") if p.is_file()}!=expected:
        raise DownloadError("Unexpected runtime files.")
    if manifest["distribution"]["nativeStatus"]!="NATIVE_ARTIFACT_ATTESTED":
        raise DownloadError("Unattested native FFI refused; Unity not started.")
    command=[sys.executable,str(stage/"Tools/BomRenderer/Deployment/deploy_download.py"),
             "--stage",str(stage),"--stable",args.root,"--version",args.version,"--boot"]
    if args.renderer_id is not None:
        command.extend(["--renderer-id",args.renderer_id])
    if args.takeover_existing:
        command.append("--takeover-existing")
    print("[07] Starting persistent setup/start/health transaction; no GitHub credentials inherited.",flush=True)
    # Python source arrived on stdin via heredoc; restore the PuTTY terminal for the existing
    # publisher-handover/backend-token prompts before replacing this credential-free process.
    terminal=os.open("/dev/tty",os.O_RDONLY)
    try:
        os.dup2(terminal,0)
    finally:
        os.close(terminal)
    os.execv(sys.executable,command)


if __name__=="__main__":
    try:
        bootstrap_main()
    except KeyboardInterrupt:
        raise SystemExit("Private deployment interrupted; credentials were not saved.")
    except Exception:
        raise SystemExit("Private deployment failed. Check token read access, integrity, OS and setup logs; no secret/redirect URL logged.")
BOM_PRIVATE_PYTHON
