# Restore the pre-6000 Kbps renderer profile - 2026-11-20

Historical profile. The current requested default is [1080p60 / 4500 Kbps with GPU conversion/NVENC](BOM_GPU_1080P60.md).
The shared updater now applies that current profile, not this archived 720p rollback.

Default output: **1280x720, 60 FPS target, H264, 4500 Kbps**.
This matches the earlier Linux HudVfx build from 2026-11-17. Runtime env overrides still take priority.
The current HUD, VFX, shader, URP high settings, combat, Socket.IO and game audio are retained.
Output resolution changes; the URP high-quality settings have not been reduced.

GPU rendering and video encoding have separate policies:

```ini
LIVEKIT_VIDEO_WIDTH=1280
LIVEKIT_VIDEO_HEIGHT=720
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=4500
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=SOFTWARE
LIVEKIT_REQUIRE_HARDWARE=0
LIVEKIT_REQUIRE_HARDWARE_RENDERING=1
```

The last flag is implemented in LiveKitPublisher.Performance.cs after the legacy hardware flag.
It rejects detected software graphics (llvmpipe/softpipe/etc.) without requiring NVENC encoding.
The graphics-device/AsyncGPUReadback checks and actual SystemInfo startup diagnostics remain active.
This cannot install drivers or choose NVIDIA on a misconfigured host. Verify the actual GPU at runtime.
No NVENC success or measured 60 FPS on the VPS is claimed by this build.

## Deploy

The complete Linux Player output is in `Builds/BomRenderer-Linux-720p-GPU-20261120`.
Keep a complete backup of the working deployment, private config and any custom native FFI plugin.
Stop the current renderer using the same supervisor/launcher before replacing the Player files.
Upload the complete output including executable, data directory, UnityPlayer.so, plugins and scripts.
Retain renderer.env, BomRenderer.local.json (if used), DISPLAY/XAUTHORITY and the working audio server.
Never copy renderer.env.example over a filled private config.

After uploading the new updater and launcher:

```bash
cd /workspace/bom-renderer
python3 update-renderer-env.py --path renderer.env
chmod +x BomRenderer.x86_64
bash inspect-renderer-gpu.sh
bash start.sh
```

The updater creates a unique private backup; it restores the video profile and requires GPU rendering.
Existing SOFTWARE/0 or explicit NVENC/1 choices, authentication, display, audio and simulcast are preserved.
The safe new defaults are SOFTWARE/0. NVENC/1 still stops publishing if actual NVIDIA encoding is absent.
Keep the working IME workaround SDL_IM_MODULE=none and XMODIFIERS=@im=none.
Keep VirtualGL egl0 when it is the validated NVIDIA display; no -nographics, -nosound or -quit.
Do not run two renderers with the same publisher identity.

The bundled stock FFI does not export livekit_bom_simulcast_v1; simulcast=auto uses a single layer with it.
If using the custom VPS FFI, retain a separate backup and check SDK compatibility before reusing that binary.
No native encoder replacement is included. No remote file has been edited or deployment performed here.

## Verify and roll back

```bash
cd /workspace/bom-renderer
grep -E 'step=(Graphics|Profile)|\[StreamingPerf\]|\[StreamingWebRTC\]' logs/Player.log | tail -n 30
nvidia-smi --query-gpu=name,utilization.gpu,utilization.encoder,memory.used --format=csv
```

Graphics must name NVIDIA/RTX and show softwareDetected=False.
Profile must show (1280, 720), captureFps=60, vSync=0, requireHardwareRendering=True.
SOFTWARE/0 should show requireHardwareEncoding=False; OpenH264 is allowed and is CPU video encoding.
Verify actual encoded/sent FPS and FE decoded frames, battle-camera/battle-audio, reconnect and subsequent matches.
To roll back, stop the renderer, restore the previous complete Player/plugin plus its matching private env backup,
then launch through the same process manager. A new Player build is required for the independent GPU policy.
