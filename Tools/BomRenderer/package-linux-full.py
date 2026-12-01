#!/usr/bin/env python3
"""Compatibility command: validate Unity's automatic ZIP without mutating an immutable release."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import sys
import zipfile

sys.path.insert(0, str(Path(__file__).resolve().parent / "Deployment"))
from deploy_common import DeployError, digest, read_env, PRIVATE
from deploy_manifest import validate


def private_values(values):
    # Public endpoint configuration contains the word token but is deliberately shipped.
    public = {"LIVEKIT_TOKEN_ENDPOINT", "BOM_TOKEN_ENDPOINT"}
    result = []
    for key, value in values.items():
        if key not in public and PRIVATE.search(key) and len(value) >= 8:
            result.extend([value.encode("utf-8"), value.encode("utf-16le")])
    return result


def scan(path, secrets):
    name = path.name.lower()
    if ((name.startswith("renderer.env") and name != "renderer.env.example") or
            name.startswith("bomrenderer.local.json") or path.suffix in {".env", ".key", ".pem", ".ppk"}):
        raise ValueError("Private file cannot be shipped: " + path.name)
    carry = b""
    with path.open("rb") as source:
        for block in iter(lambda: source.read(4 * 1024 * 1024), b""):
            data = carry + block
            if any(secret in data for secret in secrets):
                raise ValueError("Private credential detected; value omitted.")
            if re.search(rb"eyJ[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}\.[A-Za-z0-9_-]{8,}", data):
                raise ValueError("Potential JWT in " + path.name + "; value omitted.")
            carry = data[-4096:]


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build-dir", required=True, type=Path)
    parser.add_argument("--validation-dir", type=Path)
    parser.add_argument("--private-env", type=Path, help="Optional private scan input; never copied or printed.")
    args = parser.parse_args()
    output = args.build_dir.resolve(strict=True)
    manifest = validate(output)
    archive = Path(str(output) + ".zip")
    if not archive.is_file():
        raise DeployError("Automatic deployment ZIP is missing; rebuild using Unity's Linux build menu.")
    secrets = []
    if args.private_env:
        values = read_env(args.private_env)
        secrets = private_values(values)
    expected = {item["path"]: item["sha256"] for item in manifest["files"]}
    expected["build-manifest.json"] = digest(output / "build-manifest.json")
    with zipfile.ZipFile(archive) as package:
        if package.testzip() is not None or len(package.infolist()) != len(expected):
            raise DeployError("Corrupt or incomplete automatic archive.")
        seen = set()
        for item in package.infolist():
            if item.filename not in expected or item.filename in seen:
                raise DeployError("Unexpected/duplicate ZIP member.")
            seen.add(item.filename)
            with package.open(item) as source:
                value = hashlib.sha256()
                for block in iter(lambda: source.read(1024 * 1024), b""):
                    value.update(block)
            if value.hexdigest() != expected[item.filename]:
                raise DeployError("ZIP member hash mismatch: " + item.filename)
            scan(output / item.filename, secrets)
    result = {"status": "PASS", "buildId": manifest["buildId"], "files": len(expected),
              "archiveSha256": digest(archive), "mutated": False, "vmRuntimeVerified": False}
    if args.validation_dir:
        args.validation_dir.mkdir(parents=True, exist_ok=True)
        (args.validation_dir / "package-validation.json").write_text(json.dumps(result, indent=2) + "\n")
    print(json.dumps(result))


if __name__ == "__main__":
    try:
        main()
    except (DeployError, OSError, ValueError, KeyError) as error:
        print(str(error), file=sys.stderr)
        raise SystemExit(1)
