#!/usr/bin/env python3
"""Combine a successful Linux Player build and matching native tools into one complete release."""
import argparse
import json
from pathlib import Path
import re
import shutil
import stat
import sys
import zipfile

TOOLS = Path(__file__).resolve().parent
ROOT = TOOLS.parent.parent
sys.path.insert(0, str(TOOLS / "Native"))
from bom_native_common import digest
import importlib.util

spec = importlib.util.spec_from_file_location("full_bundle", TOOLS / "Native/verify-tools-bundle.py")
bundle = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bundle)
ROOT_HELPERS = bundle.ROOT_FILES
DOCUMENTS = ["NVENC-UBUNTU2204-DEPLOY.md", "NVENC-UBUNTU2204-TEST-RESULTS.md", "NVENC-SOURCE-AUDIT.md"]


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def scan(path, secrets):
    if path.name in {"renderer.env", "BomRenderer.local.json"} or path.suffix in {".key", ".pem", ".ppk"}:
        raise ValueError("Private file cannot be shipped: " + path.name)
    carry = b""
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(4 * 1024 * 1024), b""):
            data = carry + block
            if any(secret in data for secret in secrets):
                raise ValueError("Private credential detected; value omitted.")
            if re.search(rb"eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}", data):
                raise ValueError("Potential JWT detected; value omitted. File: " + path.name)
            carry = data[-8192:]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build-dir", required=True, type=Path)
    parser.add_argument("--validation-dir", required=True, type=Path)
    parser.add_argument("--private-env", type=Path, help="Optional local credential scan input; never copied or printed.")
    args = parser.parse_args()
    output = args.build_dir.resolve(strict=True)
    logs = args.validation_dir.resolve(strict=True)
    result = read_json(logs / "editor-build-result.json")
    if result["status"] != "PASS" or Path(result["output"]).resolve() != output:
        raise ValueError("A successful matching Unity build report is required.")
    audit = read_json(output / "linux-build-audit.json")
    if audit["target"] != "StandaloneLinux64" or audit["requestedSubtarget"] != "Player":
        raise ValueError("Expected Linux x86_64 graphical Player.")
    checks = {name: read_json(logs / name) for name in
              ["ring-validation.json", "streaming-validation.json", "profile-hud-validation.json"]}
    if any(item["status"] != "PASS" for item in checks.values()):
        raise ValueError("Editor validation failed.")
    bundle.verify(TOOLS)
    for source in sorted(TOOLS.rglob("*")):
        if not source.is_file() or source.suffix == ".pyc":
            continue
        if any(part in {"__pycache__", "bin", "obj"} for part in source.relative_to(TOOLS).parts):
            continue
        scan(source, [])
        destination = output / source.relative_to(ROOT)
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, destination)
    for name in ROOT_HELPERS:
        shutil.copyfile(TOOLS / name, output / name)
    for name in DOCUMENTS:
        shutil.copyfile(ROOT / "Docs" / name, output / name)
    manifest = bundle.verify(output / "Tools/BomRenderer", output)
    for name in ["BomRenderer.x86_64", "UnityPlayer.so", "BomRenderer_Data/Plugins/liblivekit_ffi.so"]:
        if not (output / name).is_file():
            raise ValueError("Missing Player dependency: " + name)
    (output / "README-FIRST.txt").write_text(
        "COMPLETE LINUX PLAYER + MATCHING UBUNTU 22.04 NVENC TOOLS\n\n"
        "This folder includes the executable, Data, UnityPlayer.so, plugins and the complete tools.\n"
        "The bundled FFI is the stock bootstrap. Native NVENC compilation/verification on the VM is REQUIRED.\n"
        "Use a NEW deployment directory; preserve the full previous working folder for rollback.\n"
        "Stop the VM renderer/supervisor before native setup. Do not overwrite a running Player.\n"
        "Supply the correct private renderer.env/local JSON separately; never overwrite it with the example.\n"
        "Preserve DISPLAY, XAUTHORITY, Pulse audio, credentials and the existing LiveKit identity.\n\n"
        "chmod +x BomRenderer.x86_64 ./*.sh\n"
        "export PATH=\"$HOME/.cargo/bin:$PATH\"\n"
        "export CUDA_HOME=/usr/local/cuda-12.8\n"
        "export CC=$(command -v clang-21 || command -v clang)\n"
        "export CXX=$(command -v clang++-21 || command -v clang++)\n"
        "unset CARGO_TARGET_DIR BOM_NATIVE_TARGET_DIR BOM_SOFTWARE_TARGET_DIR BOM_NATIVE_TOOLS_DIR\n"
        "bash ./setup-vps.sh --mode NVENC_REQUIRED --layers 3\n\n"
        "Setup preserves renderer.env. It does NOT start Unity or publish to LiveKit.\n"
        "Only after successful setup and an authorized publishing handover, run bash ./run-game.sh.\n"
        "Do not run a second publisher with the same production LiveKit identity.\n"
        "The native-only ZIP extraction command in NVENC-UBUNTU2204-DEPLOY.md is unnecessary for this FULL folder.\n"
        "That document still describes ABI checks, dependencies and native rollback.\n"
        "Targets: H264, 1080p/720p/480p, up to 60 FPS, 4500/3500/1400 Kbps.\n"
        "Hardware encoding, actual per-RID FPS and FE playback remain PENDING on the VM.\n", encoding="utf-8")
    profile = {"unity": audit["unity"], "target": audit["target"], "graphicsApis": audit["graphicsApis"],
               "pipelineId": manifest["pipelineId"], "matchedNativeTools": len(manifest["files"]),
               "bootstrapFfiSha256": digest(output / "BomRenderer_Data/Plugins/liblivekit_ffi.so"),
               "nativeBuildOnVmRequired": True, "hardwareEncodingVerified": False,
               "privateEnvIncluded": False, "modePolicyChecks": result["modePolicyChecks"], "editorValidation": checks}
    (output / "full-build-profile.json").write_text(json.dumps(profile, indent=2) + "\n", encoding="utf-8")
    secrets = []
    if args.private_env and args.private_env.is_file():
        for line in args.private_env.read_text(encoding="utf-8-sig").splitlines():
            match = re.match(r"(?:export\s+)?(?:BOM_RENDERER_TOKEN|RENDERER_TOKEN|LIVEKIT_ACCESS_TOKEN)=(.*)", line)
            if match:
                value = match[1].strip().strip("\"'")
                if len(value) >= 16:
                    secrets.append(value.encode())
    archive = output.with_suffix(".zip")
    temporary = archive.with_suffix(".zip.incomplete")
    if archive.exists() or temporary.exists():
        raise ValueError("Refusing to overwrite an existing release ZIP.")
    files = [p for p in sorted(output.rglob("*")) if p.is_file() and
             not any("DoNotShip" in part for part in p.relative_to(output).parts)]
    with zipfile.ZipFile(temporary, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=6) as package:
        for path in files:
            scan(path, secrets)
            name = path.relative_to(output).as_posix()
            package.write(path, name)
            info = package.getinfo(name)
            info.create_system = 3
            executable = path.name == "BomRenderer.x86_64" or path.suffix in {".sh", ".so"}
            info.external_attr = (stat.S_IFREG | (0o755 if executable else 0o644)) << 16
    with zipfile.ZipFile(temporary) as package:
        if package.testzip() is not None:
            raise ValueError("ZIP CRC validation failed.")
        if not (package.getinfo("BomRenderer.x86_64").external_attr >> 16) & 0o111:
            raise ValueError("Linux executable permission is missing from ZIP metadata.")
    temporary.rename(archive)
    archive.with_suffix(".zip.sha256").write_text(digest(archive) + "  " + archive.name + "\n", encoding="ascii")
    report = {"status": "PASS", "folder": str(output), "zip": str(archive), "bytes": archive.stat().st_size,
              "sha256": digest(archive), "files": len(files), "zipCRC": "PASS", "matchedNativeTools": len(manifest["files"]),
              "credentialsAndJwtScan": "PASS", "hardwareEncodingVerified": False, "nativeLinuxCompile": "PENDING on VM"}
    (logs / "package-validation.json").write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(json.dumps(report))


if __name__ == "__main__":
    main()
