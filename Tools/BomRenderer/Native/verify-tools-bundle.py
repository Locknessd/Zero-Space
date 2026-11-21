#!/usr/bin/env python3
"""Reject missing/mixed native scripts before building or replacing a plugin."""
import argparse
import json
from pathlib import Path
import sys
from bom_native_common import PIPELINE_ID, digest

ROOT_FILES = ["setup-vps.sh", "verify-vm-nvenc.sh", "verify-build-host.py", "verify-vm-drivers.py"]


def verify(root, renderer=None):
    root = root.resolve()
    manifest = json.loads((root / "native-tools.manifest.json").read_text(encoding="utf-8"))
    if manifest.get("pipelineId") != PIPELINE_ID or not manifest.get("files"):
        raise ValueError("Wrong native pipeline manifest. Extract the complete matching Tools ZIP.")
    for name, expected in manifest["files"].items():
        path = (root / name).resolve()
        if not path.is_relative_to(root) or not path.is_file() or digest(path) != expected:
            raise ValueError("Missing/mismatched tool: " + name + "; extract the complete matching Tools ZIP.")
    if renderer:
        for name in ROOT_FILES:
            path = renderer / name
            if not path.is_file() or digest(path) != manifest["files"].get(name):
                raise ValueError("Deployment root has a missing/stale " + name + "; replace matching root scripts.")
    return manifest


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--tools-root", type=Path, default=Path(__file__).resolve().parent.parent)
    parser.add_argument("--renderer-root", type=Path)
    args = parser.parse_args()
    manifest = verify(args.tools_root, args.renderer_root)
    print("PASS: matching " + manifest["pipelineId"] + "; files=" + str(len(manifest["files"])))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError) as error:
        print("Tools bundle verification FAILED: " + str(error), file=sys.stderr)
        raise SystemExit(1)
