#!/usr/bin/env python3
"""Check the native layer configuration ABI; no room connection or hardware-encoding requirement."""
import argparse
import ctypes
from pathlib import Path
import sys


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--plugin", required=True, type=Path)
    path = parser.parse_args().plugin.resolve(strict=True)
    if sys.platform != "linux":
        parser.error("Run the actual native ABI probe on Linux.")
    with path.open("rb") as stream:
        header = stream.read(20)
    if header[:5] != b"\x7fELF\x02" or int.from_bytes(header[18:20], "little") != 62:
        parser.error("Expected a Linux x86_64 ELF library.")
    library = ctypes.CDLL(str(path))
    configure = library.livekit_bom_simulcast_v1
    configure.argtypes = [ctypes.c_uint32, ctypes.c_uint32, ctypes.c_uint32]
    configure.restype = ctypes.c_uint32
    if configure(61, 1400, 3500) != 0 or configure(60, 1400, 3500) != 1:
        parser.error("Simulcast ABI rejected the configured three-layer profile.")
    print("PASS: matching simulcast ABI accepts 60 FPS, low=1400 Kbps, medium=3500 Kbps.")
    print("This verifies configuration only; encoded layer FPS must be measured during combat.")


if __name__ == "__main__":
    main()
