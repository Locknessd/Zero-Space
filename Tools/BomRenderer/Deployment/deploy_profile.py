"""Package-selected GPU/CPU policy; never infer a CPU fallback from missing NVIDIA hardware."""
import json
from pathlib import Path
from deploy_common import DeployError, KEY, emit, patch_env, read_env

PROFILE = json.loads((Path(__file__).resolve().parent.parent / "stream-profile.json").read_text())
ID = PROFILE["id"]
_selected = PROFILE.get("runtimeVariant", "GPU")

def is_auto():
    return PROFILE.get("runtimeVariant") == "AUTO"

def is_cpu():
    if _selected not in {"GPU", "CPU"}:
        raise DeployError("AUTO package has no selected device. Run setup before starting the renderer.")
    return _selected == "CPU"


FIXED = {"BOM_STREAM_PROFILE_ID": ID, "LIVEKIT_VIDEO_WIDTH": "1920", "LIVEKIT_VIDEO_HEIGHT": "1080",
         "LIVEKIT_VIDEO_FPS": "60", "LIVEKIT_VIDEO_CODEC": "H264", "LIVEKIT_VIDEO_ENCODER": "NVENC_REQUIRED",
         "LIVEKIT_REQUIRE_HARDWARE": "1", "LIVEKIT_REQUIRE_HARDWARE_RENDERING": "1",
         "LIVEKIT_VIDEO_SIMULCAST": "1", "LIVEKIT_VIDEO_LOW_HEIGHT": "480"}
_BASE = dict(FIXED)

def activate(config):
    global _selected
    selected = config.get("BOM_RENDERER_VARIANT") if is_auto() else PROFILE.get("runtimeVariant", "GPU")
    if selected not in {"GPU", "CPU"}:
        raise DeployError("AUTO device selection is missing. Run setup; no GPU/CPU mode was guessed.")
    if is_auto() and config.get("BOM_RENDERER_DEVICE", "AUTO").upper() not in {"AUTO", "GPU", "CPU"}:
        raise DeployError("BOM_RENDERER_DEVICE must be AUTO, GPU or CPU.")
    if is_auto() and config.get("BOM_RENDERER_DEVICE", "AUTO").upper() in {"GPU", "CPU"} and (
            config["BOM_RENDERER_DEVICE"].upper() != selected):
        raise DeployError("Requested device differs from the saved selection. Run setup before changing mode.")
    _selected = selected
    FIXED.clear()
    FIXED.update(_BASE, BOM_RENDERER_VARIANT=selected)
    if selected == "CPU":
        FIXED.update(LIVEKIT_VIDEO_ENCODER="SOFTWARE", LIVEKIT_REQUIRE_HARDWARE="0",
                     LIVEKIT_REQUIRE_HARDWARE_RENDERING="0", BOM_RENDERER_USE_VIRTUALGL="0",
                     LIBGL_ALWAYS_SOFTWARE="1", GALLIUM_DRIVER="llvmpipe", __GLX_VENDOR_LIBRARY_NAME="mesa",
                     LIVEKIT_PREFERRED_HW_ENCODER="")
    elif is_auto():
        FIXED["LIVEKIT_PREFERRED_HW_ENCODER"] = "nvenc"
    return selected

if not is_auto():
    activate({})
BITRATES = {"LIVEKIT_VIDEO_BITRATE_KBPS": "6500", "LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS": "2500",
            "LIVEKIT_VIDEO_LOW_BITRATE_KBPS": "1000"}


def validate(config):
    activate(config)
    from deploy_common import renderer_id
    renderer_id(config)
    for key, expected in FIXED.items():
        if config.get(key) != expected:
            raise DeployError("Production profile mismatch: " + key + "; run setup for the 1080p/720p/480p release.")
    try:
        high, medium, low = [int(config.get(key, default)) for key, default in BITRATES.items()]
    except ValueError:
        raise DeployError("Video bitrate targets must be integer kbps values.") from None
    if not 100 <= low < medium < high <= 50000 or medium > 10000:
        raise DeployError("Require 100 <= low < medium < high <= 50000 kbps; medium <= 10000.")
    return high, medium, low


def configure(path):
    config = read_env(path)
    if is_auto():
        from deploy_auto import select
        activate({"BOM_RENDERER_VARIANT": select(config)})
    else:
        activate(config)
    if not is_cpu():
        # Remove only CPU GL selection when explicitly migrating to a GPU package; keep auth/audio verbatim.
        keys = {"LIBGL_ALWAYS_SOFTWARE", "GALLIUM_DRIVER", "__GLX_VENDOR_LIBRARY_NAME"}
        lines = Path(path).read_text(encoding="utf-8-sig").splitlines(keepends=True)
        Path(path).write_text("".join(line for line in lines if not
                             ((match := KEY.fullmatch(line.strip())) and match[1] in keys)), encoding="utf-8")
    if config.get("BOM_STREAM_PROFILE_ID") != ID:
        patch_env(path, {**FIXED, **BITRATES}, replace=True)
        emit("Simulcast Profile", "info", "Migrated only public video settings to ABI2 / 1080p60:6500 / 720p60:2500 / 480p60:1000.")
    else:
        patch_env(path, FIXED, replace=is_auto())
        patch_env(path, BITRATES)
    validate(read_env(path))
