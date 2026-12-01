"""Immutable release integrity, duplicate FFI checks, and safe ZIP extraction."""
import argparse
import json
from pathlib import Path, PurePosixPath
import stat
import sys
import zipfile
from deploy_common import DeployError, digest, read_json

NATIVE = "BomRenderer_Data/Plugins/liblivekit_ffi.so"
PUBLIC_REQUIRED = ["BomRenderer.x86_64", "UnityPlayer.so", NATIVE, "setup-vps.sh", "run-game.sh",
                   "stop-game.sh", "restart-game.sh", "check-status.sh", "renderer.env.example", "README-DEPLOY.md",
                   "Tools/BomRenderer/Deployment/deploy_cli.py", "Tools/BomRenderer/stream-profile.json",
                   "Tools/BomRenderer/Native/verify-plugin-abi.py", "Tools/BomRenderer/Native/verify-simulcast-plugin.py",
                   "Tools/BomRenderer/Native/verify-nvenc-plugin.py"]
REQUIRED = ["BomRenderer.x86_64", "UnityPlayer.so", NATIVE, "setup-vps.sh", "run-game.sh", "stop-game.sh",
            "restart-game.sh", "check-status.sh", "renderer.env.example", "README-DEPLOY.md",
            "Tools/BomRenderer/Native/patch-encoder.py", "Tools/BomRenderer/Native/bom_nvenc_probe.inc",
            "Tools/BomRenderer/Native/build-linux-ffi.sh", "Tools/BomRenderer/Deployment/deploy_cli.py",
            "Tools/BomRenderer/stream-profile.json", "Tools/BomRenderer/Native/bom_pipeline.rs",
            "Tools/BomRenderer/Native/patch-exact-480.py", "Tools/BomRenderer/Native/materialize-source.py",
            "Tools/BomRenderer/Native/Source/source-manifest.json",
            "Tools/BomRenderer/Native/Source/livekit-pinned.tar.gz",
            "Tools/BomRenderer/Native/Source/protocol-pinned.tar.gz",
            "Tools/BomRenderer/Native/Source/libyuv-pinned.tar.gz"]


def duplicate_ffi(root):
    plugins = Path(root) / "BomRenderer_Data/Plugins"
    expected = Path(root) / NATIVE
    return [p for p in plugins.rglob("liblivekit_ffi.so*") if (p.is_file() or p.is_symlink()) and p != expected]


def validate(root, runtime=False):
    root = Path(root).resolve(strict=True)
    manifest = read_json(root / "build-manifest.json")
    if not manifest or manifest.get("schema") != 1 or not manifest.get("files"):
        raise DeployError("Missing/unsupported build-manifest.json; rebuild a complete Linux release.")
    required = PUBLIC_REQUIRED if manifest.get("distribution", {}).get("kind") == "public-runtime" else REQUIRED
    for name in required:
        if not (root / name).is_file():
            raise DeployError("Incomplete release: missing " + name)
    duplicates = duplicate_ffi(root)
    if duplicates:
        raise DeployError("Duplicate FFI in Unity plugin paths: " + ", ".join(str(p.relative_to(root)) for p in duplicates))
    state = read_json(root / "setup-state.json", {}) if runtime else {}
    for item in manifest["files"]:
        name, expected = item["path"], item["sha256"]
        relative = PurePosixPath(name)
        if relative.is_absolute() or ".." in relative.parts or "\\" in name:
            raise DeployError("Unsafe manifest path.")
        path = root / name
        if path.is_symlink() or not path.is_file() or root not in path.resolve().parents:
            raise DeployError("Missing/non-regular release file: " + name)
        if runtime and name == NATIVE and state.get("native", {}).get("sha256"):
            expected = state["native"]["sha256"]
        if digest(path) != expected:
            raise DeployError("Release hash mismatch: " + name)
    return manifest


def extract(archive, destination):
    destination = Path(destination).resolve()
    destination.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(archive) as package:
        names = set()
        for item in package.infolist():
            relative = PurePosixPath(item.filename)
            mode = item.external_attr >> 16
            if relative.is_absolute() or ".." in relative.parts or "\\" in item.filename or ":" in item.filename or stat.S_ISLNK(mode):
                raise DeployError("Unsafe ZIP member.")
            if item.filename.casefold() in names:
                raise DeployError("Duplicate ZIP member.")
            names.add(item.filename.casefold())
        if sum(item.file_size for item in package.infolist()) > 32 * 1024 ** 3:
            raise DeployError("Release archive exceeds the supported 32 GiB extraction budget.")
        package.extractall(destination)
    validate(destination)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    parser.add_argument("--runtime", action="store_true")
    args = parser.parse_args()
    try:
        data = validate(args.root, args.runtime)
        print(json.dumps({"status": "PASS", "buildId": data["buildId"]}))
    except (DeployError, OSError, ValueError, KeyError) as error:
        print(str(error), file=sys.stderr)
        sys.exit(1)
