"""Store explicit non-secret repository configuration locally; read-only GitHub verification, no push."""
import json
from pathlib import Path
import sys
sys.path.insert(0,str(Path(__file__).resolve().parent))
from release_common import ROOT, GIT, command, config, gh_path, read, write
from github_policy import verify_repository


def configure():
    gh = gh_path()
    report = {"gitVersion":command([GIT,"--version"]),"ghVersion":command([gh,"--version"]).splitlines()[0]}
    # Execute auth status as requested, but never output token/scopes lines or raw auth data.
    command([gh,"auth","status"])
    report["authenticatedLogin"] = command([gh,"api","user","--jq",".login"])
    if report["authenticatedLogin"].lower() != "s0nkate":
        raise ValueError("Authenticated account differs from the explicitly provided owner.")
    settings = config()
    settings.update(sourceRepository="s0nkate/bom-renderer-source",deploymentRepository="s0nkate/bom-renderer-deploy",
                    sourceBranch=command([GIT,"branch","--show-current"]),deploymentBranch="main")
    report["repositories"] = []
    for key, private in [("sourceRepository",True),("deploymentRepository",True)]:
        info = json.loads(command([gh,"api","repos/"+settings[key]]))
        verify_repository(info,settings[key],private)
        report["repositories"].append({"fullName":info["full_name"],"private":info["private"],
                                      "write":info["permissions"].get("push"),"admin":info["permissions"].get("admin"),
                                      "defaultBranch":info["default_branch"],"sizeKb":info["size"]})
    settings["approvedSourcePaths"] = []
    settings["sourcePublishingEnabled"] = False
    settings["deploymentScope"] = "compiled-runtime-only"
    settings["sourcePushAuthorization"] = "REVOKED by owner: runtime deployment only, 2026-11-23."
    # Never infer public redistribution approval from a private-source push request.
    write(ROOT/"Deployment/release-config.local.json",settings)
    write(ROOT/"Logs/PublicRelease-20261123/github-access.json",report)
    print(json.dumps(report,indent=2))


if __name__ == "__main__":
    configure()
