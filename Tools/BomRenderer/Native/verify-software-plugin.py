#!/usr/bin/env python3
"""CPU policy/correct-dimension capability only. Actual encoded OpenH264 layers require runtime stats."""
import argparse
import ctypes
import json
from pathlib import Path
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plugin", required=True, type=Path)
    args = parser.parse_args()
    if sys.platform != "linux":
        parser.error("Run the native CPU policy probe on the actual Linux x86_64 host.")
    library = ctypes.CDLL(str(args.plugin.resolve(strict=True)))
    result = {"activeWebRtcEncoderVerified": False}
    for symbol, field, expected in [("livekit_bom_encoder_policy_v1", "policyAbi", 1),
                                     ("livekit_bom_software_simulcast_v1", "softwareSimulcastAbi", 1)]:
        callback = getattr(library, symbol)
        callback.argtypes = []
        callback.restype = ctypes.c_uint32
        result[field] = callback()
        if result[field] != expected:
            raise ValueError("Unsupported CPU native capability: " + field)
    result["status"] = "PASS"
    print(json.dumps(result))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, AttributeError) as error:
        print("CPU native policy verification failed: " + str(error), file=sys.stderr)
        raise SystemExit(1)
