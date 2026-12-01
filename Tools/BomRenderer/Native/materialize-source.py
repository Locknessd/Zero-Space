#!/usr/bin/env python3
"""Extract immutable pinned upstream sources and both submodules; refuse unsafe archive entries."""
import argparse
import json
import os
from pathlib import Path, PurePosixPath
import shutil
import tarfile
from bom_native_common import PINNED_COMMIT, digest


def extract(archive, destination, strip):
    destination.mkdir(parents=True, exist_ok=True)
    links = []
    with tarfile.open(archive, "r:gz") as source:
        for member in source:
            parts = PurePosixPath(member.name).parts
            if member.name.startswith("/") or ".." in parts or "\\" in member.name or ":" in member.name:
                raise ValueError("Unsafe source archive member: " + member.name)
            parts = parts[strip:]
            if not parts:
                continue
            target = destination.joinpath(*parts)
            if member.issym():
                referent = (target.parent / member.linkname).resolve()
                if not referent.is_relative_to(destination.resolve()):
                    raise ValueError("Unsafe source symlink: " + member.name)
                links.append((target, referent))
            elif member.isdir():
                target.mkdir(parents=True, exist_ok=True)
            elif member.isfile():
                target.parent.mkdir(parents=True, exist_ok=True)
                with source.extractfile(member) as input_stream, target.open("wb") as output:
                    shutil.copyfileobj(input_stream, output)
                target.chmod(member.mode & 0o755)
            else:
                raise ValueError("Unsupported archive entry: " + member.name)
    for target, referent in links:
        target.parent.mkdir(parents=True, exist_ok=True)
        if os.name != "nt":
            target.symlink_to(os.path.relpath(referent, target.parent))
        elif referent.is_file():
            shutil.copyfile(referent, target)


def materialize(bundle, root):
    manifest_path = bundle / "source-manifest.json"
    manifest = json.loads(manifest_path.read_text())
    if manifest["upstreamCommit"] != PINNED_COMMIT or len(manifest["files"]) != 3:
        raise ValueError("Wrong pinned native source bundle.")
    for item in manifest["files"]:
        if item["file"] != Path(item["file"]).name or ".." in Path(item["destination"]).parts:
            raise ValueError("Unsafe source manifest path.")
        if digest(bundle / item["file"]) != item["sha256"]:
            raise ValueError("Source archive checksum mismatch: " + item["file"])
    stamp = root / ".bom-source.json"
    if root.exists():
        if not stamp.is_file() or json.loads(stamp.read_text()) != manifest:
            raise ValueError("Existing source directory is not this pinned bundle; choose a NEW BOM_FFI_BUILD_ROOT.")
        return manifest
    try:
        for item in manifest["files"]:
            extract(bundle / item["file"], root / item["destination"], item["stripComponents"])
        stamp.write_text(json.dumps(manifest, indent=2) + "\n")
    except Exception:
        # An incomplete directory has no attestation and will be refused on retry.
        raise
    return manifest


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("root", type=Path)
    args = parser.parse_args()
    materialize(Path(__file__).with_name("Source"), args.root.resolve())
    print("Pinned LiveKit + protocol + libyuv sources verified; no driver or Player was changed.")
