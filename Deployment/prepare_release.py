"""Prepare an isolated proposed public runtime. No GitHub writes, private native sources or implicit approval."""
import argparse
import datetime
import json
from pathlib import Path
import shutil
import stat
import sys
import zipfile
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import ROOT, config, read, sha, version, write, outside_project
from public_policy import ROOT_FILES, PLAYER_ROOT_FILES, allowed, description, tool_paths
from native_release import inspect
from security_audit import scan_file

sys.path.insert(0, str(ROOT / "Tools/BomRenderer/Deployment"))
from deploy_manifest import validate
from deploy_common import PRIVATE, read_env


def credentials(path=None):
    candidates = [Path(path)] if path else [ROOT / "Tools/BomRenderer/renderer.env",
        ROOT / "BomRenderer.local.json", Path.home() / "Desktop/renderer.env"]
    values = []
    for candidate in candidates:
        if candidate.is_file():
            entries = read(candidate) if candidate.suffix == ".json" else read_env(candidate)
            for key, value in entries.items():
                value = str(value)
                if PRIVATE.search(key) and key.lower() not in {
                        "livekit_token_endpoint", "bom_token_endpoint", "tokenendpoint"} and len(value) >= 8:
                    values += [value.encode(), value.encode("utf-16le")]
    return values


def prepare(build, destination, settings, tag, private_env=None):
    tag = version(tag)
    build = Path(build).resolve(strict=True)
    old = validate(build)
    override = settings.get("runtimeVariantOverride")
    if override not in {None, "AUTO"}:
        raise ValueError("Only explicit AUTO repackaging of the unchanged graphical Player is supported.")
    profile = read(ROOT / "Tools/BomRenderer/stream-profile.json" if override else
                   build / "Tools/BomRenderer/stream-profile.json")
    variant = profile.get("runtimeVariant", "GPU")
    if override and variant != "AUTO":
        raise ValueError("AUTO repackaging requires the actual AUTO deployment profile/example/flavor.")
    if variant not in {"GPU", "CPU", "AUTO"}:
        raise ValueError("Unsupported runtime variant.")
    destination = outside_project(destination)
    if destination.exists():
        raise ValueError("Staging already exists; preserve it and choose a new release version/output.")
    runtime = destination / "runtime"
    assets = destination / "assets"
    public = destination / "public-repository"
    runtime.mkdir(parents=True)
    assets.mkdir()
    public.mkdir()
    selected = []
    for entry in old["files"]:
        name = entry["path"]
        if not allowed(name) or not name.startswith(("BomRenderer_Data/", "MonoBleedingEdge/")) and name not in PLAYER_ROOT_FILES:
            continue
        source = build / name
        target = runtime / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
        selected.append(name)
    for name in ROOT_FILES + tool_paths():
        # Preserve built variant-specific profile/example/flavor; runtime Python modules may receive deployment fixes.
        variant_files = {"renderer.env.example", "renderer-flavor", "Tools/BomRenderer/stream-profile.json"}
        source = build / name if name in variant_files and not override else (
            ROOT / name if name.startswith("Tools/") else ROOT / "Tools/BomRenderer" / name)
        if not source.is_file():
            raise ValueError("Missing approved runtime tool: " + name)
        target = runtime / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, target)
        if target.suffix in {".py", ".sh", ".example"} or name == "renderer-flavor":
            target.write_bytes(target.read_bytes().replace(b"\r\n", b"\n"))
        if name == "renderer.env.example":
            # Public new-host defaults must not assume a developer's display or Pulse session.
            drop = ("DISPLAY=", "XAUTHORITY=", "PULSE_SERVER=", "PULSE_SINK=", "BOM_RENDERER_VGL_DISPLAY=")
            lines = [line for line in target.read_text().splitlines() if not line.startswith(drop)]
            target.write_text("\n".join(lines)+"\nBOM_APT_LOCK_TIMEOUT_SECONDS=900\n")
        selected.append(name)
    readme = settings.get("runtimeReadme", "Deployment/PRIVATE-README.md")
    if readme not in {"Deployment/PRIVATE-README.md", "Docs/BOM_BUILD_LINUX_DEPLOY.md"}:
        raise ValueError("Runtime README must be an approved repository document.")
    shutil.copyfile(ROOT / readme, runtime / "README-DEPLOY.md")
    selected.append("README-DEPLOY.md")
    native = runtime / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
    if settings.get("nativePlugin"):
        shutil.copyfile(Path(settings["nativePlugin"]), native)
    native_report = inspect(native, settings.get("nativeValidationReport"), automatic=True) if variant == "AUTO" else (
        inspect(native, settings.get("nativeValidationReport"), software=True) if variant == "CPU" else
        inspect(native, settings.get("nativeValidationReport")))
    write(destination / "native-validation.json", native_report)
    known = credentials(private_env)
    files = []
    for name in sorted(set(selected)):
        if not allowed(name):
            raise ValueError("Public allowlist rejected " + name)
        path = runtime / name
        scan_file(path, known)
        execute = name.endswith((".sh", ".so")) or name == "BomRenderer.x86_64"
        files.append({"path":name, "size":path.stat().st_size, "sha256":sha(path), "executable":execute})
    visibility = settings.get("distributionVisibility")
    approval = visibility in {"private", "public"} and settings.get(visibility + "PublicationApproved")
    blockers = []
    if native_report["status"] != "NATIVE_ARTIFACT_ATTESTED":
        blockers.append("BLOCKED_NATIVE_DISTRIBUTION")
    if not approval:
        blockers.append("WAITING_FOR_PRIVATE_PUBLICATION_APPROVAL")
    stamp = datetime.datetime.now(datetime.timezone.utc).isoformat()
    manifest = {"schema":1, "buildId":tag, "releaseVersion":tag, "buildUtc":old["buildUtc"],
                "packagedUtc":stamp, "unityVersion":old["unityVersion"], "target":old["target"],
                "runtimeVariant":variant, "productionVideoProfile":profile,
                "unityPlayerReusedFromBuild":old.get("buildId"),
                "distribution":{"kind":"public-runtime", "nativeStrategy":"prebuilt",
                                "nativeStatus":native_report["status"], "privateNativeSourceIncluded":False},
                "releaseStatus":"PENDING_VM_VALIDATION",
                "rendererProtocol":{"rendererIdEnvironment":"BOM_RENDERER_ID",
                                    "publisherIdentity":"unity-bom-arena-live-{rendererId}",
                                    "legacyPublisherIdentity":"unity-bom-arena-live",
                                    "heartbeatSeconds":1,"standbyPublishes":True,
                                    "failoverValidation":"PENDING_VM_VALIDATION"},
                "files":files}
    write(runtime / "build-manifest.json", manifest)
    validate(runtime)
    shutil.copyfile(runtime / "build-manifest.json", assets / "build-manifest.json")
    archive = assets / "BomRenderer-Linux-x86_64.zip"
    with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED, compresslevel=6) as package:
        for path in sorted(runtime.rglob("*")):
            if not path.is_file():
                continue
            name = path.relative_to(runtime).as_posix()
            if not allowed(name):
                raise ValueError("Unapproved public path: " + name)
            package.write(path, name)
            entry = package.getinfo(name)
            entry.create_system = 3
            execute = name.endswith((".sh", ".so")) or name == "BomRenderer.x86_64"
            entry.external_attr = (stat.S_IFREG | (0o755 if execute else 0o644)) << 16
    with zipfile.ZipFile(archive) as package:
        if package.testzip():
            raise ValueError("Archive CRC validation failed.")
    notes = ("# BOM Renderer " + tag + "\n\nPENDING_VM_VALIDATION\n\n" +
             variant + ": 1080p60/6500,720p60/2500,854x480p60/1000 kbps target; H264 " +
             profile["encoderPolicy"] + ", ABI2.\n\n" +
             "Native artifact: " + native_report["status"] + ".\n\n" +
             "Hot standby: stable BOM_RENDERER_ID, unique publisher identity, measured one-second heartbeat, " +
             "dynamic YOU/OTHER role and same-action promotion checkpoints. Both renderers keep publishing.\n\n" +
             "No new VM/LiveKit/frontend measurements. " +
             ("Actual NVENC sessions and " if variant == "GPU" else
              "Actual GPU/CPU mode, NVENC/OpenH264 throughput and " if variant == "AUTO" else
              "Actual OpenH264 throughput and ") +
             "all three outbound RIDs remain pending.\n")
    (assets / "release-notes.md").write_text(notes)
    checksum_names = ["BomRenderer-Linux-x86_64.zip", "build-manifest.json", "release-notes.md"]
    (assets / "SHA256SUMS").write_text("".join(sha(assets/name)+"  "+name+"\n" for name in checksum_names))
    for name, source in [("bootstrap.sh", "Deployment/bootstrap.sh"), ("README.md", "Deployment/PRIVATE-README.md")]:
        shutil.copyfile(ROOT / source, public / name)
    for name in ["DEPLOY-GPU.md", "DEPLOY-CPU.md", "DEPLOY-AUTO.md"]:
        shutil.copyfile(ROOT / "Deployment" / name, public / name)
    write(public / "release-channel.json", {"schema":1, "stable":None, "candidate":None,
                                            "note":"Populated only after authorized verified publication."})
    write(destination / "public-artifact-allowlist.json", description())
    security = {"status":"PUBLICATION_BLOCKED" if blockers else "LOCAL_SCAN_PASSED",
                "blockers":blockers, "privateSourceIncluded":False, "nativeSourceIncluded":False,
                "compiledRuntimeApproval":bool(approval), "secretScan":"PASS", "knownCredentialValuesPrinted":False,
                "selectedPublicFiles":len(files)+1, "auditScope":"Compiled runtime and explicit deployment allowlist only.",
                "unitySourceUploaded":False, "gitHistoryUploaded":False,
                "thirdPartyRedistribution":"OWNER_APPROVAL_REQUIRED", "published":False}
    write(destination / "publication-security-report.json", security)
    result = {"version":tag, "archive":str(archive), "bytes":archive.stat().st_size,
              "nativeStatus":native_report["status"], "runtimeVariant":variant,
              "sha256":sha(archive), "blockers":blockers, "publishable":not blockers, "published":False}
    write(destination / "release-summary.json", result)
    print(json.dumps(result, indent=2))
    return result


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--build", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--config", type=Path)
    p.add_argument("--version", required=True)
    p.add_argument("--private-env", type=Path)
    a = p.parse_args()
    prepare(a.build, a.out, config(a.config), a.version, a.private_env)
