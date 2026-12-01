"""Read-only POSIX lock observation; never creates/removes locks or terminates package processes."""
import ctypes
import os
from pathlib import Path
import re
import sys
import time
from deploy_common import DeployError, emit

LOCKS = ["/var/lib/dpkg/lock-frontend", "/var/lib/dpkg/lock", "/var/lib/apt/lists/lock",
         "/var/cache/apt/archives/lock"]


def timeout_seconds(env):
    try:
        value = int(env.get("BOM_APT_LOCK_TIMEOUT_SECONDS", "900"))
    except ValueError:
        raise DeployError("BOM_APT_LOCK_TIMEOUT_SECONDS must be an integer.") from None
    if not 1 <= value <= 7200:
        raise DeployError("BOM_APT_LOCK_TIMEOUT_SECONDS must be 1..7200 seconds.")
    return value


def holders():
    if sys.platform != "linux":
        return []  # Offline Windows tests cannot claim Linux lock observation.
    import fcntl
    class Flock(ctypes.Structure):
        _fields_ = [("kind", ctypes.c_short), ("whence", ctypes.c_short), ("start", ctypes.c_longlong),
                    ("length", ctypes.c_longlong), ("pid", ctypes.c_int)]
    result = []
    for name in LOCKS:
        try:
            descriptor = os.open(name, os.O_RDONLY)
        except FileNotFoundError:
            continue
        except PermissionError:
            raise DeployError("Cannot inspect APT locks; use root or sudo.") from None
        try:
            query = Flock(fcntl.F_WRLCK, os.SEEK_SET, 0, 0, 0)
            observed = Flock.from_buffer_copy(fcntl.fcntl(descriptor, fcntl.F_GETLK, bytes(query)))
            if observed.kind != fcntl.F_UNLCK:
                process = "unknown"
                try:
                    process = Path(f"/proc/{observed.pid}/comm").read_text().strip()
                    args = Path(f"/proc/{observed.pid}/cmdline").read_bytes().split(b"\0")
                    for arg in args[:2]:
                        base = Path(os.fsdecode(arg)).name
                        if base in {"unattended-upgrade", "apt.systemd.daily", "apt-get", "dpkg"}:
                            process = base
                except OSError:
                    pass
                result.append({"pid":observed.pid, "process":re.sub(r"[^A-Za-z0-9_.-]", "", process), "lock":name})
        finally:
            os.close(descriptor)
    return result


def wait_idle(env, deadline=None):
    started = time.monotonic()
    deadline = deadline if deadline is not None else started + timeout_seconds(env)
    while True:
        current = holders()
        if not current:
            return
        now = time.monotonic()
        if now >= deadline:
            raise DeployError("APT_LOCK_TIMEOUT: active package operations did not finish; no locks/processes were removed.")
        emit("Dependency Installation", "waiting", "Active Ubuntu package operation; elapsed=" +
             str(int(now-started)) + "s remaining=" + str(int(deadline-now)) + "s", holders=current)
        time.sleep(min(10, deadline-now))
