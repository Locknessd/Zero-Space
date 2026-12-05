"""Explicit, resumable GitHub publication. Uses gh authentication; never retrieves/prints access tokens."""
import argparse
import json
from pathlib import Path
import shutil
import tempfile
import urllib.request
import sys
import time
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import GIT, ROOT, command, config, gh_path, read, repository, sha, version, write, public_git_workspace
from github_policy import publication_gate, runtime_evidence, verify_repository
from source_transport import git_auth
from private_entry import trusted_command
from public_policy import REPOSITORY_FILES


def api(gh, path):
    return json.loads(command([gh, "api", path]))


def find_release(gh, repository_name, tag):
    # The by-tag endpoint may omit a draft whose Git tag is not created until publication.
    for page in range(1,101):
        rows=api(gh,"repos/"+repository_name+"/releases?per_page=100&page="+str(page))
        matches=[row for row in rows if row["tag_name"]==tag]
        if len(matches)>1:
            raise ValueError("Ambiguous existing release tag; no overwrite performed.")
        if matches:
            return matches[0]
        if len(rows)<100:
            return None
    raise ValueError("Release lookup exceeded its bounded pagination limit.")


def access(gh, cfg):
    command([gh, "auth", "status"])
    for key in ["sourceRepository","deploymentRepository"]:
        verify_repository(api(gh,"repos/"+cfg[key]),cfg[key],True)


def await_created_release(gh, repository_name, tag):
    # GitHub may acknowledge draft creation before its list/by-tag endpoints are indexed.
    for attempt in range(8):
        release = find_release(gh, repository_name, tag)
        if release is not None:
            return release
        if attempt < 7:
            time.sleep(2)
    raise ValueError("Private draft indexing is pending; retry the same version. No assets uploaded or overwritten.")


def push_source(gh, cfg, tag, release):
    # Compatibility guard for old launchers. The owner explicitly revoked source migration.
    raise ValueError("SOURCE_MIGRATION_DISABLED_BY_OWNER: publish compiled runtime only.")


def publish(cfg, release, approved=False, dry=False):
    summary = read(release / "release-summary.json")
    tag = version(summary["version"])
    variant = summary.get("runtimeVariant", "GPU")
    if dry:
        result = {"status":"DRY_RUN", "mutations":False, "sourceRepository":cfg["sourceRepository"],
                  "deploymentRepository":cfg["deploymentRepository"], "version":tag,
                  "unitySourcePushed":False, "deploymentScope":"compiled-runtime-only",
                  "blockers":summary.get("blockers"), "repositoryVisibilityVerified":False,
                  "publicationApprovalRequired":True}
        write(release / "publishing-dry-run.json", result)
        print(json.dumps(result, indent=2))
        return result
    publication_gate(cfg, release, approved)
    gh = gh_path()
    access(gh, cfg)
    public = cfg["deploymentRepository"]
    with tempfile.TemporaryDirectory(prefix="bom-public-release-", dir=public_git_workspace(cfg)) as temporary:
        checkout = Path(temporary) / "public"
        command(git_auth(gh)+["clone","https://github.com/"+public+".git",checkout])
        contents = {p.name for p in checkout.iterdir()} - {".git"}
        allowed = set(cfg["approvedPublicPaths"])
        if not contents.issubset(allowed):
            raise ValueError("Public repo contains files outside the approved public-root allowlist.")
        command([GIT, "checkout", "-B", cfg["deploymentBranch"]], cwd=checkout)
        repository_files = REPOSITORY_FILES
        for name in repository_files:
            if name not in allowed:
                raise ValueError("Public repository file is not approved: "+name)
            source = release / "public-repository" / name
            # Preserve existing stable channel pointers until the new assets are verified.
            if name == "release-channel.json" and (checkout/name).is_file():
                continue
            shutil.copyfile(source, checkout/name)
        command([GIT, "add", "--", *repository_files], cwd=checkout)
        if command([GIT, "diff", "--cached", "--name-only"], cwd=checkout):
            command([GIT, "commit", "-m", "Private token-authenticated deployment bootstrap "+tag], cwd=checkout)
        access(gh, cfg)
        command(git_auth(gh)+["push", "origin", "HEAD:refs/heads/"+cfg["deploymentBranch"]], cwd=checkout)
        public_commit = command([GIT, "rev-parse", "HEAD"], cwd=checkout)
        remote=find_release(gh,public,tag)
        if remote is None:
            command([gh, "release", "create", tag, "--repo", public, "--target", public_commit,
                     "--draft", "--prerelease", "--latest=false", "--title", "BOM "+tag+" "+variant+" PENDING_VM_VALIDATION",
                     "--notes-file", release / "assets/release-notes.md"])
            remote = await_created_release(gh,public,tag)
        if remote is None:
            raise ValueError("Private draft creation was not confirmed; nothing uploaded.")
        asset_names = ["BomRenderer-Linux-x86_64.zip", "SHA256SUMS", "build-manifest.json", "release-notes.md"]
        existing = {asset["name"]:asset for asset in remote["assets"]}
        for name in asset_names:
            local = release / "assets" / name
            if name in existing:
                check = Path(temporary) / ("check-"+name)
                check.parent.mkdir(exist_ok=True)
                command([gh, "release", "download", tag, "--repo", public, "--pattern", name, "--output", check])
                if sha(check) != sha(local):
                    raise ValueError("Existing release asset differs; choose a new version. No overwrite performed.")
            else:
                access(gh,cfg)  # Both repositories must still be private immediately before every upload.
                print("Uploading private release asset: "+name,flush=True)
                command([gh, "release", "upload", tag, local, "--repo", public], timeout=1800)
        access(gh, cfg)
        command([gh, "release", "edit", tag, "--repo", public, "--draft=false", "--prerelease", "--latest=false"])
        remote = api(gh, "repos/"+public+"/releases/tags/"+tag)
        if not set(asset_names).issubset({asset["name"] for asset in remote["assets"]}):
            raise ValueError("Release assets are incomplete; no channel/latest promotion performed.")
        for asset in remote["assets"]:
            if asset["name"] not in asset_names:
                continue
            local = release / "assets" / asset["name"]
            downloaded = Path(temporary) / ("authenticated-"+asset["name"])
            command([gh,"release","download",tag,"--repo",public,"--pattern",asset["name"],"--output",downloaded],timeout=1800)
            if downloaded.stat().st_size != local.stat().st_size or sha(downloaded) != sha(local):
                raise ValueError("Authenticated private asset verification failed; no channel promotion performed.")
        try:
            with urllib.request.urlopen("https://api.github.com/repos/"+public+"/releases/tags/"+tag,timeout=30):
                raise ValueError("Private release was readable anonymously; channel was not promoted.")
        except urllib.error.HTTPError as error:
            if error.code != 404:
                raise ValueError("Could not confirm anonymous access is denied.") from None
        channel = read(checkout / "release-channel.json")
        entry = {"version":tag, "archiveSha256":summary["sha256"], "runtimeVariant":variant,
                 "status":"PENDING_VM_VALIDATION"}
        channel.setdefault("candidates", {})[variant] = entry
        if variant in {"GPU", "AUTO"}:
            channel["candidate"] = entry  # AUTO replaces two-package deployment; retain legacy variants for rollback.
        write(checkout / "release-channel.json", channel)
        command([GIT, "add", "--", "release-channel.json"], cwd=checkout)
        if command([GIT, "diff", "--cached", "--name-only"], cwd=checkout):
            command([GIT, "commit", "-m", "Verified private candidate "+tag], cwd=checkout)
        access(gh, cfg)
        command(git_auth(gh)+["push", "origin", "HEAD:refs/heads/"+cfg["deploymentBranch"]], cwd=checkout)
        public_commit = command([GIT, "rev-parse", "HEAD"], cwd=checkout)
        result = {"status":"PENDING_VM_VALIDATION", "unitySourcePushed":False,
                  "deploymentScope":"compiled-runtime-only", "bootstrapCommit":public_commit,
                  "version":tag, "runtimeVariant":variant,
                  "archiveSha256":summary["sha256"], "bootstrapSha256":sha(checkout / "bootstrap.sh"),
                  "deploymentRepository":public, "visibility":"private",
                  "releaseUrl":"https://github.com/"+public+"/releases/tag/"+tag,
                  "authenticatedDownloadsVerified":True,"anonymousAccessDenied":True,"nativeRuntimeVerified":False}
        result["puttyCommand"] = trusted_command(public, public_commit, result["bootstrapSha256"], tag,
                                                summary["sha256"], cfg["remoteInstallRoot"])
        write(release / "publication-result.json", result)
        (release/"putty-command.txt").write_text(result["puttyCommand"]+"\n",encoding="utf-8")
        result["puttyCommands"] = {}
        for renderer_id in (["cpu1", "cpu2"] if variant == "CPU" else ["gpu1", "gpu2"]):
            command_line = trusted_command(public, public_commit, result["bootstrapSha256"], tag,
                                           summary["sha256"], cfg["remoteInstallRoot"], renderer_id)
            result["puttyCommands"][renderer_id] = command_line
            (release/("putty-"+renderer_id+".txt")).write_text(command_line+"\n",encoding="utf-8")
        write(release / "publication-result.json", result)
        print(json.dumps(result, indent=2))
        return result


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--config", type=Path)
    p.add_argument("--release", type=Path, required=True)
    p.add_argument("--approve-publication", action="store_true")
    p.add_argument("--dry-run", action="store_true")
    a = p.parse_args()
    try:
        publish(config(a.config, require_repositories=True), a.release, a.approve_publication, a.dry_run)
    except (ValueError, OSError) as error:
        print(str(error), file=__import__('sys').stderr)
        raise SystemExit(1)
