#!/usr/bin/env python3
"""Record build provenance without credentials, command lines or claiming hardware operation."""
import argparse
import json
import os
import re
from pathlib import Path
import subprocess
from bom_native_common import digest, host_glibc, PIPELINE_ID


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--source", required=True, type=Path)
    parser.add_argument("--plugin", required=True, type=Path)
    args = parser.parse_args()
    helper = Path(__file__).resolve().parent
    source_bundle = json.loads((args.source / ".bom-source.json").read_text())
    head = source_bundle["upstreamCommit"]
    rust = subprocess.check_output(["rustc", "--version"], text=True).strip()
    compiler = subprocess.check_output([os.environ.get("CXX", "clang++"), "--version"], text=True).splitlines()[0]
    webrtc_build = (args.source / "webrtc-sys/build/src/lib.rs").read_text()
    webrtc_tag = re.search(r'pub const WEBRTC_TAG: &str = "([^"]+)"', webrtc_build).group(1)
    submodules = [item["commit"] + " " + item["destination"] for item in source_bundle["files"][1:]]
    result = {"upstreamCommit": head, "rustc": rust, "compiler": compiler,
              "pipelineId": PIPELINE_ID, "hostGlibc": host_glibc(), "sourceBundle": source_bundle,
              "productionProfile": json.loads((helper.parent / "stream-profile.json").read_text()),
              "webrtcArtifactTag": webrtc_tag,
              "submoduleRevisions": submodules,
              "cargoLockSha256": digest(args.source / "Cargo.lock"),
              "librarySha256": digest(args.plugin), "buildMode": os.environ.get("BOM_NATIVE_BUILD_MODE"),
              "cudaHome": os.environ.get("CUDA_HOME"),
              "pluginAbiReportSha256": digest(args.plugin.with_suffix(".abi.json")),
              "customWebRtc": os.environ.get("LK_CUSTOM_WEBRTC"),
              "patches": {p.name: digest(p) for p in helper.iterdir()
                          if p.is_file() and p.suffix in {".py", ".rs", ".inc", ".sh"}},
              "activeWebRtcHardwareEncodingVerified": False,
              "note": "Build/ABI provenance only. VM publishing/session/frame evidence is independent."}
    output = args.plugin.with_suffix(".build.json")
    output.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print("Native build provenance: " + str(output))


if __name__ == "__main__":
    main()
