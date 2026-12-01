"""GPU/OS checks without model allowlists or driver installation."""
import json
import os
from pathlib import Path
import platform
import re
import shutil
from deploy_common import DeployError, emit, run


def os_release(path=Path("/etc/os-release")):
    values = {}
    for line in path.read_text().splitlines():
        key, separator, value = line.partition("=")
        if separator:
            values[key] = value.strip('"')
    if values.get("ID") != "ubuntu" or values.get("VERSION_ID") not in {"22.04", "24.04"}:
        raise DeployError("Supported setup targets are actual Ubuntu 22.04/24.04 x86_64.")
    return values


def gpu_check(env):
    if platform.system() != "Linux" or platform.machine() != "x86_64":
        raise DeployError("GPU deployment requires actual Linux x86_64.")
    release = os_release()
    if not shutil.which("nvidia-smi"):
        raise DeployError("NVIDIA driver/passthrough is unavailable. Provision it through the GPU provider; no driver was changed.")
    _, output = run(["nvidia-smi", "--query-gpu=name,driver_version,pci.bus_id", "--format=csv,noheader"], env=env)
    if not output.strip():
        raise DeployError("No NVIDIA device is visible from this VM/container.")
    devices = [line.strip() for line in output.splitlines() if line.strip()]
    emit("GPU Detection", "done", "; ".join(devices))
    return {"ubuntu": release["VERSION_ID"], "devices": devices,
            "scope": "GPU visibility only; GL rendering and NVENC are checked separately"}


def native_environment(root, config):
    env = dict(os.environ)
    env.update(config)
    env["BOM_RENDERER_DIR"] = str(root)
    env["BOM_NATIVE_TOOLS_DIR"] = str(Path(root) / "Tools/BomRenderer/Native")
    env["CUDA_HOME"] = config.get("CUDA_HOME") or os.environ.get("CUDA_HOME") or "/usr/local/cuda-12.8"
    env["CC"] = os.environ.get("CC", "clang-21")
    env["CXX"] = os.environ.get("CXX", "clang++-21")
    env["PATH"] = str(Path.home() / ".cargo/bin") + ":" + env.get("PATH", "")
    return env


def gl_check(env):
    prefix = []
    if env.get("BOM_RENDERER_USE_VIRTUALGL") == "1":
        if not shutil.which("vglrun") or not env.get("BOM_RENDERER_VGL_DISPLAY"):
            raise DeployError("Existing VirtualGL configuration is incomplete.")
        prefix = ["vglrun", "-d", env["BOM_RENDERER_VGL_DISPLAY"]]
    _, output = run(prefix + ["glxinfo", "-B"], env=env, timeout=20)
    renderer = next((line for line in output.splitlines() if "OpenGL renderer string:" in line), "")
    if "nvidia" not in renderer.lower() or re.search(r"llvmpipe|softpipe|swrast", output, re.I):
        raise DeployError("The selected X11/GL context is not verified NVIDIA hardware rendering: " + renderer)
    return {"renderer": renderer.strip(), "hardwareVerified": True}
