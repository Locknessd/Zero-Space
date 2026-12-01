#!/usr/bin/env python3
"""Release-time generator. Never regenerate a manifest to bypass a failed deployment check."""
import json
from pathlib import Path
from bom_native_common import PIPELINE_ID, PINNED_COMMIT, digest


def main():
    root = Path(__file__).resolve().parent.parent
    files = [root / name for name in
             ["setup-vps.sh", "verify-vm-nvenc.sh", "verify-build-host.py", "verify-vm-drivers.py"]]
    files += [p for p in sorted((root / "Native").iterdir()) if p.suffix in {".py", ".rs", ".inc", ".sh"}]
    files += sorted((root / "Native/Source").glob("*"))
    files += [root / "stream-profile.json"]
    result = {"pipelineId": PIPELINE_ID, "pinnedLiveKitCommit": PINNED_COMMIT,
              "files": {p.relative_to(root).as_posix(): digest(p) for p in files}}
    (root / "native-tools.manifest.json").write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8",
                                                    newline="\n")
    print("Wrote " + str(len(files)) + " matching native pipeline file hashes.")


if __name__ == "__main__":
    main()
