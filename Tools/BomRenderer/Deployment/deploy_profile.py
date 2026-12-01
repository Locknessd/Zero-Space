"""Single production profile, with explicit one-time non-secret migration in the staged release."""
import json
from pathlib import Path
from deploy_common import DeployError, emit, patch_env, read_env

PROFILE = json.loads((Path(__file__).resolve().parent.parent / "stream-profile.json").read_text())
ID = PROFILE["id"]
FIXED = {"BOM_STREAM_PROFILE_ID": ID, "LIVEKIT_VIDEO_WIDTH": "1920", "LIVEKIT_VIDEO_HEIGHT": "1080",
         "LIVEKIT_VIDEO_FPS": "60", "LIVEKIT_VIDEO_CODEC": "H264", "LIVEKIT_VIDEO_ENCODER": "NVENC_REQUIRED",
         "LIVEKIT_REQUIRE_HARDWARE": "1", "LIVEKIT_REQUIRE_HARDWARE_RENDERING": "1",
         "LIVEKIT_VIDEO_SIMULCAST": "1", "LIVEKIT_VIDEO_LOW_HEIGHT": "480"}
BITRATES = {"LIVEKIT_VIDEO_BITRATE_KBPS": "6500", "LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS": "2500",
            "LIVEKIT_VIDEO_LOW_BITRATE_KBPS": "1000"}


def validate(config):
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
    if config.get("BOM_STREAM_PROFILE_ID") != ID:
        patch_env(path, {**FIXED, **BITRATES}, replace=True)
        emit("Simulcast Profile", "info", "Migrated only public video settings to ABI2 / 1080p60:6500 / 720p60:2500 / 480p60:1000.")
    else:
        patch_env(path, BITRATES)
    validate(read_env(path))
