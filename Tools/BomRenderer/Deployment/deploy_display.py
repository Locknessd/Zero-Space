"""Secure X11 detection/provisioning. No xhost+, -ac, driver replacement or software-renderer fallback."""
import os
from pathlib import Path
import pwd
import re
import secrets
import shutil
import subprocess
import time
from deploy_common import DeployError, emit, run
from deploy_dependencies import apt_install
from deploy_gpu import gl_check


def user_environment(env, username):
    safe = {key: value for key, value in env.items() if not re.search(r"token|secret|password", key, re.I)}
    account = pwd.getpwnam(username)
    safe["HOME"] = account.pw_dir
    safe["USER"] = safe["LOGNAME"] = username
    return safe


def as_user(arguments, env, username, check=True):
    prefix = ["runuser", "-u", username, "--"] if os.geteuid() == 0 and pwd.getpwnam(username).pw_uid else []
    return run(prefix + [str(a) for a in arguments], env=user_environment(env, username), timeout=30, check=check)


def authorities(username, configured):
    values = [Path(configured)] if configured else []
    values += [Path(pwd.getpwnam(username).pw_dir) / ".Xauthority"]
    for command in Path("/proc").glob("[0-9]*/cmdline"):
        try:
            if (command.parent / "comm").read_text().strip() not in {"Xorg", "X", "Xwayland"}:
                continue
            parts = command.read_bytes().decode(errors="replace").split("\0")
            if parts and Path(parts[0]).name in {"Xorg", "X", "Xwayland"} and "-auth" in parts:
                values.append(Path(parts[parts.index("-auth") + 1]))
        except (OSError, ValueError, IndexError):
            pass
    return [path for path in values if path.is_file()]


def scoped_authority(source, destination, display, username):
    extracted = subprocess.run(["xauth", "-f", str(source), "nextract", "-", display],
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if extracted.returncode or not extracted.stdout.strip():
        return False
    destination.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    destination.touch(mode=0o600, exist_ok=True)
    merged = subprocess.run(["xauth", "-f", str(destination), "nmerge", "-"], input=extracted.stdout,
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if merged.returncode:
        return False
    account = pwd.getpwnam(username)
    os.chmod(destination, 0o600)
    if os.geteuid() == 0:
        os.chown(destination.parent, account.pw_uid, account.pw_gid)
        os.chown(destination, account.pw_uid, account.pw_gid)
    return True


def inspect(env, username):
    if not env.get("DISPLAY"):
        return None
    code, output = as_user(["xdpyinfo"], env, username, check=False)
    if code:
        return None
    dimensions = re.search(r"dimensions:\s+(\d+)x(\d+)", output)
    if not dimensions:
        return None
    values = tuple(map(int, dimensions.groups()))
    if values[0] < 1920 or values[1] < 1080:
        return None
    if env.get("BOM_RENDERER_USE_VIRTUALGL") == "1" and not shutil.which("vglrun"):
        raise DeployError("VirtualGL was explicitly requested but vglrun is absent; install it or review the VM config.")
    # gl_check invokes its own executable, so run the CLI probe under the final user below when non-root.
    code, output = as_user((["vglrun", "-d", env["BOM_RENDERER_VGL_DISPLAY"]]
                           if env.get("BOM_RENDERER_USE_VIRTUALGL") == "1" else []) + ["glxinfo", "-B"],
                          env, username, check=False)
    renderer = next((line.strip() for line in output.splitlines() if "OpenGL renderer string:" in line), "")
    from deploy_profile import is_cpu
    if is_cpu():
        from deploy_cpu import gl_usable
        valid, renderer = gl_usable(output)
        if code or not valid:
            return None
        return {"display": env["DISPLAY"], "xauthority": env.get("XAUTHORITY", ""),
                "dimensions": values, "renderer": renderer, "hardwareVerified": False,
                "softwareRenderingVerified": True}
    if code or "nvidia" not in renderer.lower() or re.search(r"llvmpipe|softpipe|swrast", output, re.I):
        return None
    return {"display": env["DISPLAY"], "xauthority": env.get("XAUTHORITY", ""),
            "dimensions": values, "renderer": renderer, "hardwareVerified": True}


def create_display(shared, env, username):
    from deploy_profile import is_cpu
    if is_cpu():
        from deploy_cpu import create_display as create_cpu_display
        return create_cpu_display(shared, env, username)
    if os.geteuid() != 0:
        raise DeployError("No usable NVIDIA X11 display; provisioning requires root/passwordless sudo.")
    if not shutil.which("Xorg"):
        apt_install(["xserver-xorg-core"], {**env, "DEBIAN_FRONTEND": "noninteractive"})
    drivers = list(Path("/usr/lib").glob("**/nvidia_drv.so"))
    if not drivers:
        raise DeployError("NVIDIA Xorg display module is missing. Ask the provider to expose graphics/display support; no driver was installed.")
    number = next((value for value in range(20) if not Path("/tmp/.X11-unix/X" + str(value)).exists()
                   and not Path("/tmp/.X" + str(value) + "-lock").exists()), None)
    if number is None:
        raise DeployError("No free managed X11 display number; existing sessions were not changed.")
    folder = Path(shared) / "display"
    folder.mkdir(parents=True, exist_ok=True, mode=0o700)
    auth = folder / "Xauthority"
    auth.touch(mode=0o600, exist_ok=True)
    cookie = secrets.token_hex(16)
    result = subprocess.run(["xauth", "-f", str(auth)],
                            input="add :" + str(number) + " MIT-MAGIC-COOKIE-1 " + cookie + "\n",
                            text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if result.returncode:
        raise DeployError("Could not create private X11 authorization; cookie omitted.")
    account = pwd.getpwnam(username)
    os.chown(folder, account.pw_uid, account.pw_gid)
    os.chown(auth, account.pw_uid, account.pw_gid)
    config = folder / "xorg.conf"
    config.write_text('Section "Device"\n Identifier "BOM Nvidia"\n Driver "nvidia"\n'
                      ' Option "AllowEmptyInitialConfiguration" "True"\nEndSection\n'
                      'Section "Screen"\n Identifier "BOM Screen"\n Device "BOM Nvidia"\n'
                      ' DefaultDepth 24\n SubSection "Display"\n  Depth 24\n  Virtual 1920 1080\n'
                      ' EndSubSection\nEndSection\n', encoding="utf-8")
    arguments = [shutil.which("Xorg"), ":" + str(number), "-config", str(config), "-auth", str(auth),
                 "-noreset", "-nolisten", "tcp", "-logfile", str(folder / "Xorg.log")]
    with (folder / "launcher.log").open("ab") as log:
        process = subprocess.Popen(arguments, stdin=subprocess.DEVNULL, stdout=log, stderr=log,
                                   start_new_session=True, close_fds=True)
    env.update(DISPLAY=":" + str(number), XAUTHORITY=str(auth))
    for _ in range(30):
        if process.poll() is not None:
            raise DeployError("Managed Xorg failed; inspect " + str(folder / "Xorg.log"))
        found = inspect(env, username)
        if found:
            found["managedXorgPid"] = process.pid
            return found
        time.sleep(1)
    raise DeployError("Managed X11 did not become NVIDIA/1080p ready; inspect provider/display logs.")


def ensure_display(shared, env, username):
    displays = [env["DISPLAY"]] if env.get("DISPLAY") else []
    displays += [":" + path.name[1:] for path in sorted(Path("/tmp/.X11-unix").glob("X[0-9]*"))]
    for display in dict.fromkeys(displays):
        probe = dict(env, DISPLAY=display)
        found = inspect(probe, username)
        if found:
            env.update(DISPLAY=display)
            emit("X11 Configuration", "done", "Selected package X11 renderer is usable by " + username)
            return found
        for authority in authorities(username, env.get("XAUTHORITY")):
            private = Path(shared) / "display/Xauthority"
            if scoped_authority(authority, private, display, username):
                probe["XAUTHORITY"] = str(private)
                found = inspect(probe, username)
                if found:
                    env.update(DISPLAY=display, XAUTHORITY=str(private))
                    emit("X11 Configuration", "done", "Scoped X11 authorization verified; no xhost changes.")
                    return found
    result = create_display(shared, env, username)
    emit("X11 Configuration", "done", "Created a private, authenticated display for the selected package.")
    return result
