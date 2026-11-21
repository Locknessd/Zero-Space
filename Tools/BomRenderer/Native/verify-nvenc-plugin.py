#!/usr/bin/env python3
"""Independent SDK capability/session probe; not proof of published hardware frames."""
import argparse
import ctypes
import hashlib
import json
from pathlib import Path
import sys


def probe(path, count):
    if sys.platform != "linux":
        raise ValueError("Run native probes on the actual Linux x86_64 VM.")
    with path.open("rb") as stream:
        header = stream.read(20)
    if header[:5] != b"\x7fELF\x02" or int.from_bytes(header[18:20], "little") != 62:
        raise ValueError("Expected Linux x86_64 ELF.")
    library = ctypes.CDLL(str(path))
    capability = library.livekit_bom_nvenc_v1
    capability.argtypes = []
    capability.restype = ctypes.c_uint32
    policy = library.livekit_bom_encoder_policy_v1
    policy.argtypes = []
    policy.restype = ctypes.c_uint32
    sessions = library.livekit_bom_nvenc_sessions_v1
    sessions.argtypes = [ctypes.c_uint32]
    sessions.restype = ctypes.c_uint32
    failures = library.livekit_bom_nvenc_failures_v1
    failures.argtypes = []
    failures.restype = ctypes.c_uint64
    flags = capability()
    opened = sessions(count) if count else None
    with path.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    return {"plugin": str(path), "sha256": digest, "policyAbi": policy(),
            "nvencCompiled": bool(flags & 1), "sdkNvencSessionAvailable": bool(flags & 2),
            "sessionsRequested": count, "simultaneousH264CapableSessionsOpened": opened,
            "nativeInitFailures": failures(), "activeWebRtcEncoderVerified": False,
            "resolutionSpecificEncoderInitializationVerified": False}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plugin", required=True, type=Path)
    parser.add_argument("--sessions", type=int, choices=[1, 3], default=3)
    parser.add_argument("--compiled-only", action="store_true")
    parser.add_argument("--allow-unavailable", action="store_true")
    args = parser.parse_args()
    try:
        result = probe(args.plugin.resolve(strict=True), 0 if args.compiled_only else args.sessions)
    except (OSError, ValueError, AttributeError) as error:
        print("Native probe failed: " + str(error), file=sys.stderr)
        return 2
    print(json.dumps(result), flush=True)
    if result["policyAbi"] != 1:
        return 2
    success = result["nvencCompiled"] and (args.compiled_only or
        (result["sdkNvencSessionAvailable"] and result["simultaneousH264CapableSessionsOpened"] == args.sessions))
    if not success:
        print("NVENC capability/session verification FAILED. No active encoding/FPS claim. "
              "AUTO/SOFTWARE may continue only when explicitly allowed.", file=sys.stderr)
    return 0 if success or args.allow_unavailable else 1


if __name__ == "__main__":
    raise SystemExit(main())
