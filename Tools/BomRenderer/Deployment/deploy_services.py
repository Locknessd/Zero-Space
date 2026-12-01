"""Persistent renderer operation with systemd or an isolated detached supervisor."""
import hashlib
import os
from pathlib import Path, PurePosixPath
import pwd
import shutil
import re
import tempfile
import subprocess
import sys
from deploy_common import DeployError, emit, read_json, run, setup_state, shared_dir, write_json
from deploy_process import renderer_conflicts, find_renderer, matching, terminate


def has_systemd():
    try:
        return Path("/proc/1/comm").read_text().strip() == "systemd" and shutil.which("systemctl")
    except OSError:
        return False


def unit_name(stable):
    return "bom-renderer-" + hashlib.sha256(str(stable).encode()).hexdigest()[:12] + ".service"


UNIT_DIRECTORY = Path("/etc/systemd/system")


def unit_string(text, *, command=False):
    """systemd argument/Environment quoting, not shell quoting. Exec also expands $ variables."""
    value = str(text)
    if any(ord(char) < 32 or ord(char) == 127 for char in value):
        raise DeployError("Invalid control character in systemd value.")
    value = value.replace("\\", "\\\\").replace('"', '\\"').replace("%", "%%")
    if command:
        value = value.replace("$", "$$")
    return '"' + value + '"'


def working_directory(value):
    # This directive takes an absolute path scalar, not an unquoted command argument list.
    value = str(value)
    if not value.startswith("/") or ".." in PurePosixPath(value).parts or any(
            char.isspace() or char in '\\"\0' for char in value):
        raise DeployError("WorkingDirectory requires a safe absolute POSIX path.")
    return value.replace("%", "%%")


def unit_definitions(state, resources_enabled):
    stable = PurePosixPath(state["stablePath"])
    directory = working_directory(state["stablePath"])
    user = state["rendererUser"]
    if not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_.-]*[$]?|[0-9]+", user):
        raise DeployError("Invalid systemd renderer user.")
    name = unit_name(stable)
    resource = name.replace(".service", "-resources.service")
    units = {}
    if resources_enabled:
        units[resource] = "\n".join(["[Unit]", "Description=BOM private GPU display/audio recovery",
            "After=network-online.target graphical.target", "", "[Service]", "Type=oneshot",
            "RemainAfterExit=yes", "User=root", "UMask=0077", "ExecStart=/usr/bin/python3 " +
            unit_string(stable / "Tools/BomRenderer/Deployment/deploy_boot_resources.py", command=True) +
            " --root " + unit_string(stable, command=True), "TimeoutStartSec=120", ""])
    units[name] = "\n".join(["[Unit]", "Description=BOM Arena GPU Renderer",
        "After=network-online.target graphical.target",
        ("Requires=" + resource + "\nAfter=" + resource) if resources_enabled else "",
        "Wants=network-online.target", "StartLimitIntervalSec=120", "StartLimitBurst=5", "", "[Service]",
        "Type=simple", "User=" + user, "WorkingDirectory=" + directory,
        "Environment=" + unit_string("BOM_RENDERER_SHARED_DIR=" + state["sharedDir"]),
        "ExecStart=/bin/bash " + unit_string(stable / "run-renderer.sh", command=True), "Restart=always",
        "RestartSec=3", "KillSignal=SIGTERM", "TimeoutStopSec=30", "SendSIGKILL=no", "UMask=0077",
        "StandardOutput=journal", "StandardError=journal", "", "[Install]", "WantedBy=multi-user.target", ""])
    return units


def unit_state(name):
    code, output = run(["systemctl", "show", name, "--property=LoadState,ActiveState,FragmentPath,UnitFileState,NeedDaemonReload"],
                       check=False)
    values = dict(line.split("=", 1) for line in output.splitlines() if "=" in line)
    if code and not (code == 4 and values.get("LoadState") == "not-found"):
        raise DeployError("Cannot inspect systemd service: " + output)
    if not values.get("LoadState") or not values.get("ActiveState"):
        raise DeployError("Incomplete systemd service state; no missing-service assumption was made.")
    return values


def verify_units(units):
    with tempfile.TemporaryDirectory(prefix="bom-unit-verify-") as folder:
        paths = []
        for name, content in units.items():
            path = Path(folder) / name
            path.write_text(content, encoding="utf-8")
            paths.append(path)
        environment = dict(os.environ, SYSTEMD_UNIT_PATH=str(folder) + ":")
        run(["systemd-analyze", "verify", *paths], env=environment)


def write_unit(path, content):
    handle, temporary = tempfile.mkstemp(prefix=path.name + ".", dir=path.parent)
    try:
        with os.fdopen(handle, "wb") as output:
            output.write(content)
        os.chmod(temporary, 0o644)
        os.replace(temporary, path)
    finally:
        if Path(temporary).exists():
            Path(temporary).unlink()


def configure(root, boot=False):
    if not has_systemd():
        return {"kind": "detached-supervisor", "bootEnabled": False,
                "note": "Provider container startup hook is required after container restart."}
    if os.geteuid() != 0:
        raise DeployError("Configuring a systemd service requires root or passwordless sudo.")
    state = setup_state(root)
    name = unit_name(state["stablePath"])
    before = unit_state(name)
    enabled = before.get("UnitFileState", "").startswith("enabled")
    resources_enabled = boot or enabled
    units = unit_definitions(state, resources_enabled)
    verify_units(units)  # Reject bad settings before touching installed units or stopping the old player.
    backup = {}
    for filename in units:
        path = UNIT_DIRECTORY / filename
        if path.is_symlink() or (path.exists() and not path.is_file()):
            raise DeployError("Managed unit path is not a regular file: " + str(path))
        backup[path] = path.read_bytes() if path.exists() else None
    try:
        for filename, content in units.items():
            write_unit(UNIT_DIRECTORY / filename, content.encode("utf-8"))
        run(["systemctl", "daemon-reload"])
        for filename in units:
            if unit_state(filename)["LoadState"] != "loaded":
                raise DeployError("Generated unit did not load successfully: " + filename)
    except Exception as error:
        try:
            for path, content in backup.items():
                if content is None:
                    path.unlink(missing_ok=True)
                else:
                    write_unit(path, content)
            run(["systemctl", "daemon-reload"])
        except Exception as restore_error:
            raise DeployError("Unit installation failed: " + str(error) +
                              "; unit restoration also failed: " + str(restore_error)) from error
        raise
    return {"kind": "systemd", "unit": name, "bootEnabled": enabled,
            "resourceRecoveryUnit": name.replace(".service", "-resources.service") if resources_enabled else None}


def stop_systemd(name):
    state = unit_state(name)
    paths = [directory / name for directory in [UNIT_DIRECTORY, Path("/run/systemd/system"),
                                               Path("/usr/lib/systemd/system"), Path("/lib/systemd/system")]]
    present = any(path.exists() or path.is_symlink() for path in paths)
    if state.get("NeedDaemonReload") == "yes" or state["LoadState"] == "not-found" and present:
        run(["systemctl", "daemon-reload"])
        state = unit_state(name)
    if state["LoadState"] == "not-found" and not present and not state.get("FragmentPath") and \
            state["ActiveState"] == "inactive":
        return  # Explicitly confirmed absent. No blanket suppression of systemctl errors.
    if state["LoadState"] != "loaded":
        raise DeployError("Cannot safely stop systemd unit with LoadState=" + state["LoadState"] + ": " + name)
    run(["systemctl", "stop", name])
    if unit_state(name)["ActiveState"] != "inactive":
        raise DeployError("Systemd service did not stop: " + name)


def start(root, boot=False, prepared=None):
    root = Path(root).resolve(strict=True)
    state = setup_state(root)
    if not state:
        raise DeployError("Run setup-vps.sh before starting the renderer.")
    if find_renderer(root):
        emit("Renderer Startup", "done", "The intended renderer is already running.")
        return
    from deploy_common import read_env, renderer_env
    if renderer_conflicts(read_env(renderer_env(root))):
        raise DeployError("Another BomRenderer is already running. Stop the previous publisher before starting.")
    shared = shared_dir(root)
    supervisor = read_json(shared / "supervisor.json", {})
    if matching(supervisor.get("supervisor")):
        raise DeployError("A supervisor already owns this renderer; inspect status instead of starting another.")
    log = root / "logs/Player.log"
    if log.is_file():
        from deploy_common import utc
        log.rename(log.with_name("Player.before-" + utc().replace(":", "") + ".log"))
    service = prepared if prepared is not None else configure(root, boot)
    if service["kind"] == "systemd" and boot:
        run(["systemctl", "enable", service["unit"]])
        service["bootEnabled"] = unit_state(service["unit"]).get("UnitFileState", "").startswith("enabled")
        if not service["bootEnabled"]:
            raise DeployError("Service enablement was not confirmed.")
    write_json(shared / "service.json", service)
    if service["kind"] == "systemd":
        run(["systemctl", "start", service["unit"]])
    else:
        args = [sys.executable, root / "Tools/BomRenderer/Deployment/deploy_supervisor.py",
                "--root", root, "--shared", shared]
        if os.geteuid() == 0 and pwd.getpwnam(state["rendererUser"]).pw_uid:
            args = ["runuser", "-u", state["rendererUser"], "--"] + args
        with (shared / "supervisor.log").open("ab") as output:
            subprocess.Popen([str(a) for a in args], cwd=root, stdin=subprocess.DEVNULL,
                             stdout=output, stderr=output, start_new_session=True, close_fds=True)
    emit("Renderer Startup", "done", "Persistent renderer started; media health is checked separately.")


def stop(root):
    root = Path(root).resolve(strict=True)
    shared = shared_dir(root)
    service = read_json(shared / "service.json", {})
    if service.get("kind") == "systemd" and has_systemd():
        stop_systemd(service["unit"])
    else:
        supervisor = read_json(shared / "supervisor.json", {}).get("supervisor")
        if supervisor and matching(supervisor):
            terminate(supervisor)
    for process in find_renderer(root):
        terminate(process)
    emit("Renderer Stop", "done", "The exact renderer and its managed supervisor are stopped.")
