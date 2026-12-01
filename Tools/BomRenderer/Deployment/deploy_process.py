"""Exact executable/PID identity checks; no broad pkill or credential-bearing cmdline inspection."""
import os
from pathlib import Path
import signal
import time
from deploy_common import DeployError


def identity(pid, proc=Path("/proc")):
    try:
        folder = proc / str(int(pid))
        data = (folder / "stat").read_text()
        tail = data[data.rfind(")") + 2:].split()
        executable = os.readlink(folder / "exe")
        deleted = executable.endswith(" (deleted)")
        if deleted:
            executable = executable[:-10]
        return {"pid": int(pid), "startTicks": tail[19], "exe": executable,
                "state": tail[0], "deletedExecutable": deleted}
    except (OSError, ValueError, IndexError):
        return None


def matching(expected):
    current = identity(expected.get("pid", 0)) if expected else None
    return bool(current and current["startTicks"] == expected.get("startTicks") and
                current["exe"] == expected.get("exe") and current["state"] != "Z")


def find_renderer(root):
    expected = str((Path(root) / "BomRenderer.x86_64").resolve())
    result = []
    for entry in Path("/proc").glob("[0-9]*"):
        data = identity(entry.name)
        if data and data["exe"] == expected and data["state"] != "Z":
            result.append(data)
    return result


def all_renderers():
    result = []
    for entry in Path("/proc").glob("[0-9]*"):
        data = identity(entry.name)
        if data and Path(data["exe"]).name == "BomRenderer.x86_64" and data["state"] != "Z":
            result.append(data)
    return result


def renderer_conflicts(config):
    from deploy_common import renderer_id
    wanted = renderer_id(config)
    processes = all_renderers()
    if not wanted:
        return processes  # Legacy singleton behavior.
    conflicts = []
    for process in processes:
        try:
            fields = (Path("/proc") / str(process["pid"]) / "environ").read_bytes().split(b"\0")
            active = next((part.split(b"=", 1)[1].decode("ascii") for part in fields
                           if part.startswith(b"BOM_RENDERER_ID=")), "")
            if active == wanted:
                conflicts.append(process)
        except (OSError, UnicodeError):
            conflicts.append(process)  # Fail closed when the other identity cannot be inspected.
    return conflicts


def terminate(expected, seconds=30):
    if not matching(expected):
        return
    os.kill(expected["pid"], signal.SIGTERM)
    deadline = time.monotonic() + seconds
    while time.monotonic() < deadline:
        if not matching(expected):
            return
        time.sleep(.25)
    raise DeployError("Renderer did not stop within the grace period; no automatic SIGKILL was sent.")


def loaded_ffi(pid):
    paths = set()
    try:
        for line in (Path("/proc") / str(pid) / "maps").read_text().splitlines():
            parts = line.split(None, 5)
            if len(parts) == 6 and "liblivekit_ffi.so" in parts[5]:
                paths.add(parts[5].replace("\\040", " "))
    except OSError:
        pass
    return sorted(paths)
