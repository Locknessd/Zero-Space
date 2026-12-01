"""Package Editor-only SSH tooling and a matching Linux tools subset. Never upload/deploy anything."""
import argparse
import hashlib
import json
from pathlib import Path
import stat
import zipfile

ROOT = Path(__file__).resolve().parents[2]


def sha(path):
    value = hashlib.sha256()
    with path.open("rb") as source:
        for block in iter(lambda: source.read(1024 * 1024), b""):
            value.update(block)
    return value.hexdigest()


def archive(path, files):
    if path.exists():
        raise ValueError("Existing artifact preserved; choose a new version: " + str(path))
    with zipfile.ZipFile(path, "x", zipfile.ZIP_DEFLATED, compresslevel=6) as package:
        for name, source in sorted(files.items()):
            if Path(name).name in {"renderer.env", "BomRenderer.local.json"} or Path(name).suffix in {".ppk", ".pem", ".key"}:
                raise ValueError("Private release path rejected.")
            package.write(source, name)
            entry = package.getinfo(name)
            entry.create_system = 3
            entry.external_attr = (stat.S_IFREG | (0o755 if name.endswith((".sh", ".exe")) else 0o644)) << 16
    with zipfile.ZipFile(path) as package:
        if package.testzip():
            raise ValueError("ZIP integrity check failed.")
    path.with_suffix(path.suffix + ".sha256").write_text(sha(path) + "  " + path.name + "\n")
    return {"path": str(path), "sha256": sha(path), "bytes": path.stat().st_size, "files": len(files)}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--linux", required=True, type=Path)
    parser.add_argument("--version", required=True)
    args = parser.parse_args()
    linux = args.linux.resolve(strict=True)
    data = json.loads((linux / "build-manifest.json").read_text())
    runtime_tools = {}
    for entry in data["files"]:
        name = entry["path"]
        if name.startswith(("Tools/", "Docs/")) or name.endswith(".sh") or name.endswith(".example") or \
                name in {"README-DEPLOY.md", "verify-build-host.py", "verify-vm-drivers.py"}:
            runtime_tools[name] = linux / name
    editor = {}
    source = ROOT / "EditorTools/BomRendererDeploy"
    for file in source.rglob("*"):
        if not file.is_file() or any(p in {"bin", "obj", "__pycache__", "test-results"} for p in file.relative_to(source).parts):
            continue
        editor[file.relative_to(ROOT).as_posix()] = file
    for pattern in ["BomVpsDeployWindow*", "BomDeploy*", "BomRendererBuild*", "BomRendererGraphicsScope*"]:
        for file in (ROOT / "Assets/Editor").glob(pattern):
            if file.is_file():
                editor[file.relative_to(ROOT).as_posix()] = file
    editor["Docs/BOM_ONE_CLICK_DEPLOY.md"] = ROOT / "Docs/BOM_ONE_CLICK_DEPLOY.md"
    editor["Docs/BOM_DEPLOY_AUDIT_20261123.md"] = ROOT / "Docs/BOM_DEPLOY_AUDIT_20261123.md"
    editor["Docs/BOM_SIMULCAST480_20261123.md"] = ROOT / "Docs/BOM_SIMULCAST480_20261123.md"
    results = [archive(ROOT / "Builds" / ("BomRenderer-Tools-" + args.version + ".zip"), runtime_tools),
               archive(ROOT / "Builds" / ("BomRenderer-EditorDeploy-" + args.version + ".zip"), editor)]
    print(json.dumps({"linuxBuildId": data["buildId"], "artifacts": results}, indent=2))


if __name__ == "__main__":
    main()
