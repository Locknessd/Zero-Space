# Restore 1080p streaming — 2026-11-19

Historical profile. The current requested default is [720p60 / 4500 Kbps](BOM_720P_RESTORE.md).
The shared updater now restores that current profile; do not use it to request this older 1080p profile.

The Linux renderer defaults to 1920×1080, 60 FPS, H.264 and 6000 Kbps again.
The QHD preset remains available as an explicit option. Runtime environment overrides still take priority.
HUD v2, status inset, VFX, shaders, URP high settings, combat, Socket.IO, room/identity and game audio are unchanged.
As in the earlier 1080p build, the Game View follows the streaming resolution. No encoder or readback rewrite is included.

## Runtime configuration

The build does not contain the private VPS renderer.env or credentials. In the existing VPS env, update:

```ini
LIVEKIT_VIDEO_WIDTH=1920
LIVEKIT_VIDEO_HEIGHT=1080
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=6000
```

Keep the working encoder policy. In particular, do not replace an existing SOFTWARE / hardware=0 configuration
with the blank example or enable a required NVENC backend that has not been verified.
The updated update-renderer-env.py restores the video targets and preserves existing LIVEKIT_VIDEO_ENCODER,
LIVEKIT_REQUIRE_HARDWARE, credential, DISPLAY/XAUTHORITY, Pulse server/sink and simulcast values.
The updater makes a unique private backup before writing. Start/restart only after updating the intended env file.

After uploading the new updater, while retaining the private host env:

```bash
cd /workspace/bom-renderer
python3 update-renderer-env.py --path renderer.env
chmod +x BomRenderer.x86_64
```

Restart through the existing supervisor, or stop the old foreground instance before `bash start.sh`.

## Build and deploy

Use Unity 6000.4.0f1, Tools → Streaming → BOM → Build Linux Renderer, graphical Linux x86_64 Player.
This source/profile change requires a new Player build. Output for this restoration:
`Builds/BomRenderer-Linux-1080p-20261119`.

Upload the complete Player output and updated launcher scripts into a staging directory.
Retain the working private host config and the custom VPS liblivekit_ffi.so with BOM simulcast support.
The repository's stock Linux plugin does not export livekit_bom_simulcast_v1; overwriting the custom plugin
with it would make simulcast=auto fall back to a single layer. Check SDK/FFI version compatibility before swapping.
Keep the previous complete deployment and native plugin backup for rollback. No remote deploy is performed here.

Use the same working supervisor or foreground launcher. Keep graphics/audio enabled and the Linux IME workaround.
Do not start a second renderer using the same publisher identity.

## Acceptance

- Profile: 1920×1080, capture/render target 60, vSync=0, expected encoder and hardware flags.
- With the custom FFI: simulcast high=1920×1080, medium=1280×720, low=854×480, highKbps=6000.
- Outbound RID f reports 1920×1080; verify encoded/sent FPS rather than relying on configured FPS.
- Verify FE decoded resolution/FPS, audio/video sync, consecutive matches and reconnect.

Restoring resolution does not establish 60 FPS, CPU capacity or NVENC success on the VPS.
Rollback restores the prior Player, native plugin and private config together, using the same process manager.
