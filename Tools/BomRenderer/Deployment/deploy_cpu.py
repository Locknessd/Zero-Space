"""Explicit CPU-only package support. No NVIDIA detection, driver installation or hardware claims."""
import os
from pathlib import Path
import platform
import pwd
import re
import secrets
import shutil
import subprocess
import sys
import time
from deploy_common import DeployError, digest, emit, run, utc


def system_check(env):
    from deploy_gpu import os_release
    if platform.system() != "Linux" or platform.machine() != "x86_64":
        raise DeployError("CPU deployment requires actual Linux x86_64.")
    release = os_release()
    emit("CPU Renderer", "info", "Explicit llvmpipe/OpenH264 package; configured 60 FPS is not measured throughput.")
    return {"ubuntu": release["VERSION_ID"], "devices": [], "runtimeVariant": "CPU"}


def install_dependencies(env):
    from deploy_dependencies import apt_install, package_installed
    packages = ["xvfb", "libgl1-mesa-dri", "libglx-mesa0"]
    apt_install([p for p in packages if not package_installed(p)], {**env, "DEBIAN_FRONTEND": "noninteractive"})


def gl_usable(output):
    renderer = next((line.strip() for line in output.splitlines() if "OpenGL renderer string:" in line), "")
    version = re.search(r"OpenGL (?:core profile )?version string:\s*(\d+)\.(\d+)", output)
    supported = version and tuple(map(int, version.groups())) >= (4, 3)
    return bool(supported and "llvmpipe" in renderer.lower()), renderer


def create_display(shared, env, username):
    from deploy_display import as_user, inspect
    if not shutil.which("Xvfb"):
        raise DeployError("CPU display requires Xvfb and Mesa. Re-run setup with dependencies enabled.")
    number = next((n for n in range(20, 100) if not Path("/tmp/.X11-unix/X" + str(n)).exists()
                   and not Path("/tmp/.X" + str(n) + "-lock").exists()), None)
    if number is None:
        raise DeployError("No free CPU X11 display; existing displays were preserved.")
    folder = Path(shared) / "display"
    folder.mkdir(parents=True, exist_ok=True, mode=0o700)
    auth = folder / "Xauthority"
    auth.touch(mode=0o600, exist_ok=True)
    cookie = secrets.token_hex(16)
    result = subprocess.run(["xauth", "-f", str(auth)],
                            input="add :" + str(number) + " MIT-MAGIC-COOKIE-1 " + cookie + "\n",
                            text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    if result.returncode:
        raise DeployError("Cannot create private CPU X11 authorization; cookie omitted.")
    account = pwd.getpwnam(username)
    if os.geteuid() == 0:
        os.chown(folder, account.pw_uid, account.pw_gid)
        os.chown(auth, account.pw_uid, account.pw_gid)
    env.update(DISPLAY=":" + str(number), XAUTHORITY=str(auth))
    from deploy_display import user_environment
    prefix = ["runuser", "-u", username, "--"] if os.geteuid() == 0 and account.pw_uid else []
    command = prefix + [shutil.which("Xvfb"), env["DISPLAY"], "-screen", "0", "1920x1080x24",
                        "-auth", str(auth), "-nolisten", "tcp", "+extension", "GLX", "-noreset"]
    with (folder / "Xvfb.log").open("ab") as log:
        process = subprocess.Popen(command, env=user_environment(env, username), stdin=subprocess.DEVNULL,
                                   stdout=log, stderr=log, start_new_session=True, close_fds=True)
    for _ in range(30):
        if process.poll() is not None:
            raise DeployError("CPU Xvfb exited. Inspect " + str(folder / "Xvfb.log"))
        found = inspect(env, username)
        if found:
            found["managedXvfbPid"] = process.pid
            return found
        time.sleep(1)
    raise DeployError("CPU X11/llvmpipe/OpenGL 4.3 validation failed. No fake GL version was applied.")


def verify_native(root, env, layers=3):
    from deploy_native import parse_last_json
    root = Path(root)
    tools = root / "Tools/BomRenderer/Native"
    plugin = root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
    _, abi = run([sys.executable, tools / "verify-plugin-abi.py", "--plugin", plugin], env=env)
    run([sys.executable, tools / "verify-simulcast-plugin.py", "--plugin", plugin, "--low-height", "480",
         "--low-kbps", env.get("LIVEKIT_VIDEO_LOW_BITRATE_KBPS", "1000"),
         "--medium-kbps", env.get("LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS", "2500")], env=env)
    _, policy = run([sys.executable, tools / "verify-software-plugin.py", "--plugin", plugin], env=env)
    result = parse_last_json(policy)
    if result.get("policyAbi") != 1 or result.get("softwareSimulcastAbi") != 1:
        raise DeployError("CPU package requires encoder policy ABI1 and software simulcast capability v1.")
    return {"sha256": digest(plugin), "policyAbi": 1, "simulcastAbi": 2, "pipelineMetricsAbi": 1,
            "exact480Contract": 1, "softwareSimulcastAbi": 1, "encoderPolicy": "SOFTWARE", "verifiedUtc": utc(),
            "abiProbe": parse_last_json(abi), "activeWebRtcEncoderVerified": False,
            "note": "ABI/dependencies only; OpenH264 frames must be verified in runtime WebRTC stats."}
