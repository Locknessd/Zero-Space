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
