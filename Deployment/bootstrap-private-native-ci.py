"""Upload only approved native build inputs to an isolated private CI branch; never publishes a runtime."""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import sys
import tempfile
import time
sys.path.insert(0,str(Path(__file__).resolve().parent))
from release_common import ROOT, GIT, command, config, gh_path, read, sha, write
from github_policy import verify_repository
from source_transport import git_auth
from security_audit import findings, scan_file


def bootstrap(settings, native_mode="NVENC"):
    if native_mode not in {"NVENC", "SOFTWARE", "WINDOWS_SOFTWARE"}:
        raise ValueError("Explicit NVENC/SOFTWARE build mode required.")
    gh = gh_path()
    repository = settings["sourceRepository"]
    verify_repository(json.loads(command([gh,"api","repos/"+repository])),repository,True)
    manifest = read(ROOT/"Tools/BomRenderer/native-tools.manifest.json")
    files = ["Tools/BomRenderer/native-tools.manifest.json"]
    for name, digest in manifest["files"].items():
        relative = "Tools/BomRenderer/"+name
        path = ROOT/relative
        if not path.is_file() or sha(path) != digest:
            raise ValueError("Native input does not match its manifest: "+relative)
        files.append(relative)
    files += ["Deployment/"+name for name in [".dockerignore","native-builder.Dockerfile",
              "build-native-artifact.sh","record-native-attestation.py","release_common.py","verify-cpu-load.sh"]]
    files.append(".github/workflows/native-ffi-candidate.yml")
    if native_mode == "WINDOWS_SOFTWARE":
        files += ["Deployment/build-windows-ffi.ps1", "Deployment/windows_native.py"]
    branch = "ci/native-ffi-"+datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    with tempfile.TemporaryDirectory(prefix="bom-private-native-") as temporary:
        checkout = Path(temporary)
        for name in files:
            source = ROOT/name
            scan_file(source)
            if source.suffix in {".py",".sh",".json",".yml"} and findings(source.read_bytes(),name):
                raise ValueError("Private CI input requires a credential review: "+name)
            target = checkout/name
            target.parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(source,target)
        (checkout/".gitattributes").write_text("* -text\n")
        write(checkout/"native-input-provenance.json",{
            "projectHead":command([GIT,"rev-parse","HEAD"]),
            "workingNativeInputs":True,"privateOnly":True,
            "files":{name:sha(ROOT/name) for name in files},
            "hardwareRuntimeVerified":False})
        command([GIT,"init","--initial-branch",branch],cwd=checkout)
        for field in ["user.name","user.email"]:
            command([GIT,"config",field,command([GIT,"config","--get",field])],cwd=checkout)
        command([GIT,"add","--",*files,".gitattributes","native-input-provenance.json"],cwd=checkout)
        command([GIT,"commit","-m","Approved private native ABI2 build inputs; no runtime publication"],cwd=checkout)
        verify_repository(json.loads(command([gh,"api","repos/"+repository])),repository,True)
        command(git_auth(gh)+["push","https://github.com/"+repository+".git","HEAD:refs/heads/"+branch],
                cwd=checkout,timeout=600)
        commit = command([GIT,"rev-parse","HEAD"],cwd=checkout)
    result = {"repository":repository,"branch":branch,"commit":commit,"privateOnly":True,
              "originalHistoryChanged":False,"publicRuntimePublished":False,"nativeInputs":len(files)}
    write(ROOT/"Logs/PublicRelease-20261123/private-native-ci.json",result)
    print(json.dumps(result,indent=2),flush=True)
    # A first workflow in a new repository is indexed asynchronously after the push.
    for attempt in range(20):
        workflows=json.loads(command([gh,"workflow","list","--repo",repository,"--all","--json","path"]))
        if any(item.get("path")==".github/workflows/native-ffi-candidate.yml" for item in workflows):
            break
        time.sleep(3)
    else:
        raise ValueError("Private inputs pushed; workflow registration pending. Inspect the saved receipt before retrying dispatch.")
    command([gh,"workflow","run","native-ffi-candidate.yml","--repo",repository,"--ref",branch,
             "-f","nativeMode="+native_mode],timeout=120)
    print("Private native build dispatched. ABI/runtime results must be inspected; nothing published publicly.",flush=True)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--config",type=Path,required=True)
    parser.add_argument("--approve-private-ci",action="store_true")
    parser.add_argument("--native-mode",choices=["NVENC","SOFTWARE","WINDOWS_SOFTWARE"],default="NVENC")
    args=parser.parse_args()
    if not args.approve_private_ci:
        parser.error("Explicit private workflow/source authorization required.")
    bootstrap(config(args.config,require_repositories=True),args.native_mode)
