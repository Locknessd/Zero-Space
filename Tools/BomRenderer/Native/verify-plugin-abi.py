#!/usr/bin/env python3
"""Check actual ELF requirements, installed dependency resolution and eager loading before install."""
import argparse
import ctypes
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from bom_native_common import digest, host_glibc, version

EXPORTS = ["livekit_ffi_initialize", "livekit_ffi_request", "livekit_ffi_drop_handle",
           "livekit_bom_simulcast_v1", "livekit_bom_nvenc_v1", "livekit_bom_encoder_policy_v1",
           "livekit_bom_nvenc_sessions_v1", "livekit_bom_nvenc_failures_v1", "livekit_bom_simulcast_v2",
           "livekit_bom_pipeline_metrics_v1", "livekit_bom_pipeline_counter_v1"]
EXPORTS.append("livekit_bom_simulcast_480_contract_v1")


def evaluate_requirements(text, actual_glibc, maximum=None):
    # Only version NEEDS, not versions merely defined/exported by this object.
    needs = text.split("Version needs section", 1)[1] if "Version needs section" in text else ""
    values = sorted(set(re.findall(r"Name:\s+(GLIBC_[A-Za-z0-9_.]+)", needs)))
    limit = min(version(actual_glibc), version(maximum)) if maximum else version(actual_glibc)
    if "GLIBC_PRIVATE" in values:
        raise ValueError("Plugin imports private glibc ABI; refusing installation.")
    numbers = [name[6:] for name in values if re.fullmatch(r"GLIBC_\d+(?:\.\d+)+", name)]
    unsupported = [value for value in numbers if version(value) > limit]
    if unsupported:
        raise ValueError("Plugin requires GLIBC_" + max(unsupported, key=version) +
                         "; allowed " + ".".join(map(str, limit)) +
                         ". Rebuild on the target glibc/sysroot; do not replace system libc.")
    return values


def run(arguments):
    result = subprocess.run(arguments, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT,
                            env={**os.environ, "LC_ALL": "C"})
    if result.returncode:
        raise ValueError("ABI command failed: " + arguments[0] + "\n" + result.stdout[-5000:])
    return result.stdout


def verify(path, maximum=None):
    if sys.platform != "linux":
        raise ValueError("Actual ABI validation requires the target Linux VM.")
    with path.open("rb") as stream:
        header = stream.read(20)
    if header[:6] != b"\x7fELF\x02\x01" or int.from_bytes(header[18:20], "little") != 62:
        raise ValueError("Expected little-endian Linux x86_64 ELF64.")
    actual = host_glibc()
    requirements = evaluate_requirements(run(["readelf", "--version-info", str(path)]), actual, maximum)
    dependencies = run(["ldd", "-r", str(path)])
    if re.search(r"not found|undefined symbol|version .*not found", dependencies, re.I):
        raise ValueError("Plugin/dependency ABI unresolved; nothing installed:\n" + dependencies[-5000:])
    # RTLD_NOW validates actual transitive symbol resolution, not just file existence.
    library = ctypes.CDLL(str(path), mode=os.RTLD_NOW | os.RTLD_LOCAL)
    for name in EXPORTS:
        getattr(library, name)
    return {"status": "PASS", "plugin": str(path), "sha256": digest(path), "hostGlibc": actual,
            "maxGlibc": maximum, "requiredGlibcVersions": requirements,
            "dependencies": dependencies.splitlines(), "requiredExports": EXPORTS,
            "eagerLoadVerified": True, "nvencHardwareEncodingVerified": False}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plugin", required=True, type=Path)
    parser.add_argument("--max-glibc")
    parser.add_argument("--report", type=Path)
    args = parser.parse_args()
    result = verify(args.plugin.resolve(strict=True), args.max_glibc)
    if args.report:
        args.report.write_text(json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result), flush=True)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, AttributeError) as error:
        print("Plugin ABI verification FAILED: " + str(error), file=sys.stderr)
        raise SystemExit(1)
