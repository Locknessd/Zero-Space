"""Python 3.10-compatible native deployment primitives; no credential/config reads."""
import ctypes
import hashlib
import re

PINNED_COMMIT = "7f3ddc08bda60e318d4acdd1625b0723ac6c009f"
PIPELINE_ID = "bom-nvenc-vm-ubuntu2204-v2"


def digest(path):
    value = hashlib.sha256()
    with path.open("rb") as stream:
        for block in iter(lambda: stream.read(1024 * 1024), b""):
            value.update(block)
    return value.hexdigest()


def version(value):
    if not re.fullmatch(r"\d+(?:\.\d+)+", value):
        raise ValueError("Invalid ABI version: " + value)
    return tuple(int(part) for part in value.split("."))


def host_glibc():
    function = ctypes.CDLL(None).gnu_get_libc_version
    function.argtypes = []
    function.restype = ctypes.c_char_p
    return function().decode("ascii")
