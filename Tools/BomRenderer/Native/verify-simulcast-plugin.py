#!/usr/bin/env python3
"""Check the native layer configuration ABI; no room connection or hardware-encoding requirement."""
import argparse
import ctypes
import json
from pathlib import Path
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plugin", required=True, type=Path)
    parser.add_argument("--low-height", choices=["480"], default="480")
    parser.add_argument("--low-kbps", type=int, default=1000)
    parser.add_argument("--medium-kbps", type=int, default=2500)
    args = parser.parse_args()
    path = args.plugin.resolve(strict=True)
    if sys.platform != "linux":
        parser.error("Run the actual native ABI probe on Linux.")
    with path.open("rb") as stream:
        header = stream.read(20)
    if header[:5] != b"\x7fELF\x02" or int.from_bytes(header[18:20], "little") != 62:
        parser.error("Expected a Linux x86_64 ELF library.")
    library = ctypes.CDLL(str(path))
    configure = library.livekit_bom_simulcast_v2
    configure.argtypes = [ctypes.c_uint32] * 5
    configure.restype = ctypes.c_uint32
    if configure(61, 854, 480, args.low_kbps, args.medium_kbps) != 0 or \
            configure(60, 854, 480, args.low_kbps, args.medium_kbps) != 2:
        parser.error("Current ABI v2 rejected 854x480/1280x720 at target60; no downgrade is allowed.")
    metrics = library.livekit_bom_pipeline_metrics_v1
    metrics.argtypes = []
    metrics.restype = ctypes.c_uint32
    if metrics() != 1:
        parser.error("Pipeline metrics ABI1 is required.")
    contract = library.livekit_bom_simulcast_480_contract_v1
    contract.argtypes = []
    contract.restype = ctypes.c_uint32
    if contract() != 1:
        parser.error("Exact480 contract is absent; old ABI2 configurations alone are insufficient.")
    print(json.dumps({"status": "PASS", "simulcastAbi": 2, "pipelineMetricsAbi": 1, "exact480Contract": 1,
                      "low": "854x480", "medium": "1280x720", "targetFps": 60,
                      "lowKbps": args.low_kbps, "mediumKbps": args.medium_kbps,
                      "actualEncodedLayersVerified": False}))


if __name__ == "__main__":
    main()
