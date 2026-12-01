#!/usr/bin/env python3
"""Update only streaming settings in an existing private host config; never print credentials."""
import argparse
import datetime
import os
from pathlib import Path
import re
import tempfile

TARGET = {
    "BOM_RENDERER_QUALITY": "high",
    "BOM_ADAPTIVE_RENDER_SCALE": "1",
    "LIVEKIT_VIDEO_WIDTH": "1920",
    "LIVEKIT_VIDEO_HEIGHT": "1080",
    "LIVEKIT_VIDEO_FPS": "60",
    "LIVEKIT_VIDEO_BITRATE_KBPS": "6500",
    "LIVEKIT_VIDEO_CODEC": "H264",
    "LIVEKIT_VIDEO_ENCODER": "SOFTWARE",
    "LIVEKIT_PREFERRED_HW_ENCODER": "",
    "LIVEKIT_GPU_I420": "0",
    "LIVEKIT_VIDEO_SIMULCAST": "1",
    "LIVEKIT_VIDEO_LOW_HEIGHT": "480",
    "LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS": "2500",
    "LIVEKIT_VIDEO_LOW_BITRATE_KBPS": "1000",
    "BOM_STREAM_PROFILE_ID": "bom-nvenc-1080-720-480-v2-20261123",
    "LIVEKIT_REQUIRE_HARDWARE": "0",
    "LIVEKIT_REQUIRE_HARDWARE_RENDERING": "1",
    "BOM_HUD_BOTTOM_INSET": "128",
    "LIVEKIT_READBACK_RING_SIZE": "8",
    "LIVEKIT_MAX_FRAME_AGE_MS": "150",
    "LIVEKIT_AUDIO_ENABLED": "1",
    "LIVEKIT_MAX_RECONNECT_ATTEMPTS": "0",
    "LIVEKIT_MAX_RECONNECT_DELAY_SECONDS": "15",
    "BOM_RENDERER_DISABLE_IME": "1",
    "SDL_IM_MODULE": "none",
    "XMODIFIERS": "@im=none",
}
DEFAULTS = {
    "BOM_RENDERER_USE_VIRTUALGL": "0",
    "BOM_RENDERER_VGL_DISPLAY": "egl0",
    "DISPLAY": ":20",
    "PULSE_SERVER": "unix:/run/user/1001/pulse/native",
    "PULSE_SINK": "bom_stream",
}
ASSIGNMENT = re.compile(r"^\s*(?:export\s+)?([A-Za-z_][A-Za-z_0-9]*)=")


def update(path, encoder_mode="NVENC_REQUIRED", simulcast="1"):
    if encoder_mode not in {"NVENC_REQUIRED", "AUTO", "SOFTWARE"} or simulcast not in {"0", "1"}:
        raise ValueError("Invalid public encoder mode or layer selection.")
    target = {**TARGET, "LIVEKIT_VIDEO_ENCODER": encoder_mode,
              "LIVEKIT_PREFERRED_HW_ENCODER": "nvenc" if encoder_mode != "SOFTWARE" else "",
              "LIVEKIT_REQUIRE_HARDWARE": "1" if encoder_mode == "NVENC_REQUIRED" else "0",
              "LIVEKIT_VIDEO_SIMULCAST": simulcast}
    if path.is_symlink() or not path.is_file():
        raise ValueError("Expected an existing regular renderer.env; no file or credentials were created.")
    original = path.read_bytes()
    text = original.decode("utf-8-sig")
    lines = []
    seen = set()
    for line in text.splitlines():
        match = ASSIGNMENT.match(line)
        key = match.group(1) if match else None
        if key in target:
            if key not in seen:
                lines.append(key + "=" + target[key])
        else:
            lines.append(line)
        if key:
            seen.add(key)
    for key, value in {**target, **DEFAULTS}.items():
        if key not in seen:
            lines.append(key + "=" + value)
    stamp = datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
    backup = path.with_name(path.name + ".before-vm-encoder-" + stamp)
    descriptor = os.open(backup, os.O_WRONLY | os.O_CREAT | os.O_EXCL, 0o600)
    with os.fdopen(descriptor, "wb") as output:
        output.write(original)
    descriptor, temporary = tempfile.mkstemp(prefix=".renderer-env-", dir=path.parent)
    try:
        with os.fdopen(descriptor, "w", encoding="utf-8", newline="\n") as output:
            output.write("\n".join(lines) + "\n")
            output.flush()
            os.fsync(output.fileno())
        os.chmod(temporary, 0o600)
        if hasattr(os, "chown"):
            info = path.stat()
            os.chown(temporary, info.st_uid, info.st_gid)
        os.replace(temporary, path)
    finally:
        if os.path.exists(temporary):
            os.unlink(temporary)
    print("Updated streaming settings; existing authentication, DISPLAY, PULSE and XAUTHORITY retained.")
    print("Private backup: " + str(backup))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--path", type=Path, default=Path(__file__).resolve().parent / "renderer.env")
    parser.add_argument("--encoder-mode", choices=["NVENC_REQUIRED", "AUTO", "SOFTWARE"], default="NVENC_REQUIRED")
    parser.add_argument("--simulcast", choices=["0", "1"], default="1")
    args = parser.parse_args()
    try:
        update(args.path.absolute(), args.encoder_mode, args.simulcast)
    except (OSError, UnicodeError, ValueError):
        parser.exit(1, "Config update failed; verify file ownership, permissions and UTF-8 format. Values omitted.\n")


if __name__ == "__main__":
    main()
