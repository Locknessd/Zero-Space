#!/usr/bin/env python3
"""Read-only loader/CUDA checks. A successful result is not an NVENC encode test."""
import ctypes as ct
import json
from pathlib import Path
import sys


def function(lib, name, arguments):
    value = getattr(lib, name)
    value.argtypes = arguments
    value.restype = ct.c_int
    return value


def main():
    if sys.platform != "linux":
        raise ValueError("Run on the actual Linux VM.")
    cuda = ct.CDLL("libcuda.so.1")
    nvenc = ct.CDLL("libnvidia-encode.so.1")
    version = ct.c_int()
    if function(cuda, "cuDriverGetVersion", [ct.POINTER(ct.c_int)])(ct.byref(version)) != 0:
        raise ValueError("cuDriverGetVersion failed.")
    status = function(cuda, "cuInit", [ct.c_uint])(0)
    print(json.dumps({"step": "CUDA.init", "status": status, "driverAPI": version.value}), flush=True)
    if status:
        raise ValueError("CUDA initialization failed; inspect driver/device mapping. Status=" + str(status))
    count = ct.c_int()
    status = function(cuda, "cuDeviceGetCount", [ct.POINTER(ct.c_int)])(ct.byref(count))
    if status or count.value < 1:
        raise ValueError("No accessible CUDA devices. Status=" + str(status))
    maximum = ct.c_uint32()
    status = function(nvenc, "NvEncodeAPIGetMaxSupportedVersion", [ct.POINTER(ct.c_uint32)])(ct.byref(maximum))
    print(json.dumps({"step": "NVENC.api", "status": status, "major": maximum.value >> 4,
                      "minor": maximum.value & 15, "cudaDevices": count.value,
                      "sessionOrEncodingVerified": False}), flush=True)
    if status:
        raise ValueError("NVENC driver API query failed. Status=" + str(status))
    paths = set()
    for line in Path("/proc/self/maps").read_text().splitlines():
        path = line.split()[-1]
        if path.startswith("/") and ("libcuda.so" in path or "libnvidia-encode.so" in path):
            paths.add(path)
    print(json.dumps({"loadedDriverPaths": sorted(paths)}))


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, AttributeError) as error:
        print("VM driver preflight FAILED: " + str(error), file=sys.stderr)
        raise SystemExit(1)
