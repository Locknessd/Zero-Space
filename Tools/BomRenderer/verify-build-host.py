#!/usr/bin/env python3
"""Validate actual Linux/glibc and compile/run a CPU dependency ABI probe. Never starts Unity."""
import argparse
import ctypes
import json
import os
from pathlib import Path
import platform
import re
import shlex
import shutil
import subprocess
import sys
import tempfile


def command(arguments, cwd=None):
    result = subprocess.run(arguments, cwd=cwd, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    if result.returncode:
        raise ValueError("Dependency check failed: " + arguments[0] + "\n" + result.stdout[-4000:])
    return result.stdout.strip()


def validate_os(release, glibc, machine, system, python_version):
    minimum = {"22.04": (2, 35), "24.04": (2, 39)}
    distro = release.get("VERSION_ID")
    if system != "Linux" or machine != "x86_64" or release.get("ID") != "ubuntu" or distro not in minimum:
        raise ValueError("Validated targets are Ubuntu 22.04/24.04 Linux x86_64.")
    actual = tuple(int(part) for part in glibc.split("."))
    if actual != minimum[distro]:
        raise ValueError("Unexpected glibc for Ubuntu " + distro + ": " + glibc + "; refusing an unvalidated ABI.")
    if python_version < (3, 10):
        raise ValueError("Python 3.10+ is required.")


def runtime():
    release = {}
    for line in Path("/etc/os-release").read_text().splitlines():
        key, sep, value = line.partition("=")
        if sep:
            release[key] = value.strip('"\'')
    function = ctypes.CDLL(None).gnu_get_libc_version
    function.restype = ctypes.c_char_p
    function.argtypes = []
    glibc = function().decode("ascii")
    validate_os(release, glibc, platform.machine(), platform.system(), sys.version_info[:2])
    return {"os": release.get("PRETTY_NAME"), "glibc": glibc, "python": platform.python_version(),
            "architecture": platform.machine(), "pluginAbiVerified": False}


def validate_cuda_probe(output):
    match = re.search(r"CUDA_HEADER_VERSION=(\d+)", output)
    if not match or match[1] != "12080":
        raise ValueError("This deployment requires actual CUDA 12.8 headers (12080); check CUDA_HOME. " + output)


def build_dependencies(mode, source):
    cc = os.environ.get("CC", "clang-21")
    cxx = os.environ.get("CXX", "clang++-21")
    for tool in [cc, cxx, "cargo", "rustc", "git", "cmake", "pkg-config", "protoc", "readelf", "nm", "ldd"]:
        if not shutil.which(tool):
            raise ValueError("Missing build dependency: " + tool)
    versions = {}
    for tool in [cc, cxx]:
        first = command([tool, "--version"]).splitlines()[0]
        match = re.search(r"\bversion\s+(\d+)", first)
        if not match or int(match[1]) != 21:
            raise ValueError("Pinned WebRTC requires Clang 21; actual " + first)
        versions[tool] = first
    # Run inside the pinned checkout so rustup honors its rust-toolchain.toml.
    for tool in ["rustc", "cargo"]:
        first = command([tool, "--version"], source).splitlines()[0]
        if not re.match(tool + r" 1\.97\.1\b", first):
            raise ValueError("Pinned Rust/Cargo 1.97.1 required; actual " + first)
        versions[tool] = first
    packages = ["glib-2.0", "gobject-2.0", "gio-2.0", "libjpeg"]
    versions["pkgConfig"] = {p: command(["pkg-config", "--modversion", p]) for p in packages}
    flags = shlex.split(command(["pkg-config", "--cflags", "--libs"] + packages))
    includes = ["#include <cstdio>", "#include <string>", "#include <glib.h>", "#include <jpeglib.h>"]
    extra = []
    if mode == "NVENC":
        cuda = Path(os.environ.get("CUDA_HOME", "/usr/local/cuda-12.8"))
        if not (cuda / "include/cuda.h").is_file():
            raise ValueError("NVENC requires the real CUDA_HOME/include/cuda.h; CUDA_HOME=" + str(cuda))
        includes.append("#include <cuda.h>")
        extra = ["-I" + str(cuda / "include")]
    code = "\n".join(includes) + "\nint main() { jpeg_error_mgr e; jpeg_std_error(&e);\n"
    code += 'std::string s = "ABI probe"; if (g_get_monotonic_time() <= 0) return 3;\n'
    if mode == "NVENC":
        code += 'std::printf("CUDA_HEADER_VERSION=%d\\n", CUDA_VERSION);\n'
    code += "return s.empty() ? 2 : 0; }\n"
    with tempfile.TemporaryDirectory(prefix="bom-native-dependency-") as folder:
        path = Path(folder)
        (path / "probe.cpp").write_text(code)
        command([cxx, "-std=c++20", str(path / "probe.cpp"), "-o", str(path / "probe")] + extra + flags)
        output = command([str(path / "probe")])
        if mode == "NVENC":
            validate_cuda_probe(output)
        versions["dependencyAbiProbe"] = output or "PASS"
    return versions


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", action="store_true")
    parser.add_argument("--mode", choices=["NVENC", "SOFTWARE"], default="NVENC")
    parser.add_argument("--source", type=Path)
    args = parser.parse_args()
    if sys.platform != "linux":
        raise ValueError("Run host/ABI checks on the actual Linux VM.")
    result = runtime()
    if args.build:
        result["buildDependencies"] = build_dependencies(args.mode, args.source)
    print(json.dumps(result), flush=True)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, AttributeError) as error:
        print("Build host verification FAILED: " + str(error), file=sys.stderr)
        raise SystemExit(1)
