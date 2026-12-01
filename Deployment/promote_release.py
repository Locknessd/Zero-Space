"""Promote an explicitly approved, measured candidate. Does not run benchmarks or invent VM evidence."""
import argparse
from pathlib import Path
import tempfile
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import GIT, command, config, gh_path, read, sha, version, write, public_git_workspace
from github_policy import runtime_evidence
from publish_release import access, api, trusted_command
from source_transport import git_auth


def promote(cfg, tag, evidence, approved):
    if not approved:
        raise ValueError("Explicit stable-promotion approval is required.")
    review = runtime_evidence(evidence)
    submitted = read(evidence)
    if submitted.get("releaseVersion") != tag:
        raise ValueError("Runtime evidence must identify this exact release version.")
    gh = gh_path()
    access(gh, cfg)
    public = cfg["deploymentRepository"]
    remote = api(gh, "repos/"+public+"/releases/tags/"+version(tag))
    if remote["draft"] or len(remote["assets"]) < 4:
        raise ValueError("Only a fully published candidate can be promoted.")
    with tempfile.TemporaryDirectory(prefix="bom-public-promotion-", dir=public_git_workspace(cfg)) as temporary:
        checkout = Path(temporary) / "public"
        command(git_auth(gh)+["clone","https://github.com/"+public+".git",checkout])
        command([GIT, "checkout", cfg["deploymentBranch"]], cwd=checkout)
        channel = read(checkout / "release-channel.json")
        candidate = channel.get("candidate")
        if not candidate or candidate["version"] != tag:
            raise ValueError("Candidate channel does not match requested release.")
        if submitted.get("archiveSha256") != candidate["archiveSha256"]:
            raise ValueError("Runtime evidence archive hash does not match this candidate.")
        channel["stable"] = dict(candidate, status="RUNTIME_VALIDATED", evidenceSha256=sha(evidence))
        write(checkout / "release-channel.json", channel)
        command([GIT, "add", "--", "release-channel.json"], cwd=checkout)
        if command([GIT, "diff", "--cached", "--name-only"], cwd=checkout):
            command([GIT, "commit", "-m", "Approved measured stable "+tag], cwd=checkout)
        access(gh, cfg)
        command(git_auth(gh)+["push", "origin", "HEAD:refs/heads/"+cfg["deploymentBranch"]], cwd=checkout)
        command([gh, "release", "edit", tag, "--repo", public, "--prerelease=false", "--latest=true"])
        commit = command([GIT, "rev-parse", "HEAD"], cwd=checkout)
        result = dict(review, version=tag, publicBootstrapCommit=commit,
                      puttyCommand=trusted_command(public, commit, sha(checkout / "bootstrap.sh"), tag,
                                                  candidate["archiveSha256"], cfg["remoteInstallRoot"]))
        return result


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--config", type=Path, required=True)
    p.add_argument("--version", required=True)
    p.add_argument("--vm-evidence", type=Path, required=True)
    p.add_argument("--approve-promotion", action="store_true")
    a = p.parse_args()
    import json
    print(json.dumps(promote(config(a.config, True), a.version, a.vm_evidence, a.approve_promotion), indent=2))
