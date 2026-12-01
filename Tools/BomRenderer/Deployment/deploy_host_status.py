"""Read-only current VM status, separate from setup attestation and Player GPU evidence."""
import os
import re
import shutil
from deploy_common import run
from deploy_display import as_user


def current(config, state):
    result = {"gpu": "unavailable", "display": "unavailable", "displayVerified": False}
    try:
        if shutil.which("nvidia-smi"):
            code, output = run(["nvidia-smi", "--query-gpu=name,driver_version", "--format=csv,noheader"],
                               timeout=5, check=False)
            if code == 0:
                result["gpu"] = output.strip()
        if config.get("DISPLAY") and state.get("rendererUser"):
            code, output = as_user(["xdpyinfo"], dict(os.environ, **config), state["rendererUser"], check=False)
            dimensions = re.search(r"dimensions:\s+(\d+)x(\d+)", output)
            if code == 0 and dimensions:
                result["display"] = {"name": config["DISPLAY"], "dimensions": list(map(int, dimensions.groups()))}
                result["displayVerified"] = True
    except (OSError, RuntimeError) as error:
        result["error"] = str(error)
    return result
