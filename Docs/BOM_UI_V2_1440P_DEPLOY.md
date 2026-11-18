# BOM HUD v2 and 1440p GPU renderer — 2026-11-19

This upgrade uses the actual 50 production sprites in `Assets/Sprites/newUI/BOM_Arena_UI_v2`.
The supplied layout/manifest define logical 1920×1080 geometry, exact 2× source images and 9-slice borders.
The original raster HUD is retained on disk but is no longer referenced by the runtime skin.

## UI and graphics

- HP, shield and Ultimate use aligned background/fill/frame layers. A RectMask2D crops the declared fill region;
  it does not shrink the source image or squeeze its corners as the value changes. Both fill directions work.
- Names, values, rescues, turn, statuses and notices remain dynamic English text. Font sizes are larger;
  forced italics were removed. Avatar masks and frames use the same logical canvas.
- Statuses sit **128 logical pixels above the bottom** instead of 28, leaving space for FE playback controls.
  Override `BOM_HUD_BOTTOM_INSET=128` in the private host env; allowed range is 28–300 in the 1080p HUD space.
  All active server statuses remain visible; the world-VFX cap remains a separate setting.
- The existing cartoon shader, character textures, outlines, VFX and high-quality URP settings are retained.
  Battle HP/contact timing, Socket.IO, token authentication, rooms, track names and audio are unchanged.

## Video profile and honest hardware policy

"2K" in this release means **QHD 2560×1440, 16:9**, targeting 60 FPS and 12,000 Kbps H.264.
The new preset was appended to the enum so old serialized preset values do not change meaning.
Custom simulcast no longer forces a 1920×1080 high layer. Its lower layers remain 1280×720 and 854×480;
without the custom extension, `auto` keeps a single configured 2560×1440 layer.

```ini
BOM_RENDERER_QUALITY=high
BOM_ADAPTIVE_RENDER_SCALE=1
BOM_HUD_BOTTOM_INSET=128
LIVEKIT_VIDEO_WIDTH=2560
LIVEKIT_VIDEO_HEIGHT=1440
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=12000
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=NVENC
LIVEKIT_REQUIRE_HARDWARE=1
LIVEKIT_VIDEO_SIMULCAST=auto
LIVEKIT_AUDIO_ENABLED=1
```

`LIVEKIT_REQUIRE_HARDWARE` now controls **both** graphics-device and encoder requirements. Previously it only
changed the graphics check, while choosing NVENC always made CPU encoding fatal. The startup Profile log now
shows both effective flags. Explicit `0` allows software encoding without the NVENC guard closing the room;
hardware statistics still report false. With `1`, OpenH264/libvpx are rejected; `AUTO` cannot bypass this policy.
Software encoder selection with hardware required is rejected as a contradictory configuration.

The repository Linux FFI binary contains NVIDIA H264/NvEncoder implementation names. This is build-time evidence,
not proof that a live encoder session can open on a particular container. There is no claim of zero-copy:
the existing bounded AsyncGPUReadback ring still transfers GPU frames to CPU memory before FFI submission.

## Linux build

Use Unity 6000.4.0f1 and `Tools → Streaming → BOM → Build Linux Renderer`, selecting a fresh output folder.
This builds the graphical Linux x86_64 Player, Mono/OpenGL Core, LoadingScene and BattleScene, and includes
the new UI/shaders and launcher/probe scripts. Do not use Dedicated Server, `-nographics` or `-nosound`.
Use the complete output folder. Local credentials and private env are not copied by the build.

## Stage on Vast.ai

Upload the release ZIP into `/workspace`. Keep the working env, audio/display session and native dependencies.
The example assumes these new staging/backup names do not already exist:

```bash
cd /workspace
unzip -q BomRenderer-Linux-UIv2-1440p-20261119.zip -d bom-renderer-next-20261119
cp -p bom-renderer/renderer.env bom-renderer-next-20261119/renderer.env
if [ -f bom-renderer/BomRenderer.local.json ]; then
  cp -p bom-renderer/BomRenderer.local.json bom-renderer-next-20261119/BomRenderer.local.json
fi
# If the host uses the matching custom FFI/simulcast build (Unity SDK 2.1.1 / FFI 0.13.2):
cp -p bom-renderer/BomRenderer_Data/Plugins/liblivekit_ffi.so \
  bom-renderer-next-20261119/BomRenderer_Data/Plugins/liblivekit_ffi.so
cd bom-renderer-next-20261119
python3 update-renderer-env.py --path renderer.env
chmod 600 renderer.env
chmod +x BomRenderer.x86_64 *.sh
bash inspect-renderer-gpu.sh
bash probe-nvenc.sh
```

The updater sets this release's profile and hardware requirement to 1, creates a private backup and preserves
credentials, DISPLAY/XAUTHORITY, Pulse/PipeWire settings and explicit simulcast choice. It does not modify VPS
drivers or mount missing NVIDIA libraries. Keep `SDL_IM_MODULE=none`, `XMODIFIERS=@im=none`, VirtualGL `egl0`,
the working `DISPLAY=:20`, `PULSE_SERVER` and `PULSE_SINK` values.

`probe-nvenc.sh` uses a short synthetic FFmpeg NVENC encode if FFmpeg is available. Exit 2 means that probe was
skipped; exit 1/error requires investigation. Even a successful FFmpeg probe does not prove LiveKit selected NVENC.

NVIDIA Container Runtime must expose the needed driver libraries. Its `video` capability provides Video Codec SDK
support, while graphics/display and compute/utility cover the renderer, CUDA and diagnostics. Configure capabilities
when creating the container, for example `NVIDIA_DRIVER_CAPABILITIES=compute,utility,graphics,display,video`.
Putting that line into a running renderer's env cannot retroactively mount missing driver libraries.
See [NVIDIA's driver capability documentation](https://docs.nvidia.com/datacenter/cloud-native/container-toolkit/latest/docker-specialized.html#driver-capabilities).
If driver access works but the custom FFI still selects OpenH264, investigate/rebuild that native library with the
pinned tooling in `Tools/BomRenderer/Native`; do not label the software fallback as GPU encoding.

Stop the old process through its existing supervisor before swapping folders. With the supplied supervisor setup:

```bash
supervisorctl stop bom-renderer
cd /workspace
mv bom-renderer bom-renderer-before-20261119
mv bom-renderer-next-20261119 bom-renderer
supervisorctl start bom-renderer
```

For a foreground process, stop it cleanly, swap the folders, then run `bash /workspace/bom-renderer/start.sh`.
Only one renderer should own the room/identity at once.

## Acceptance on the real host

```bash
cd /workspace/bom-renderer
bash inspect-renderer-gpu.sh
nvidia-smi dmon -s u -d 1
grep -E '\[StreamingWebRTC\]|\[StreamingPerf\]|step=(Graphics|Profile|Audio.Published)' \
  logs/Player.log | tail -n 60
```

Check actual NVIDIA graphics device, high-layer dimensions 2560×1440, encoderName containing NVIDIA H264/NVENC
and `hardwareEncoding=true`, plus increasing encode/stream frames. Configured FPS and bitrate are targets.
The FE's badge is not proof of decoded resolution: inspect video.videoWidth/video.videoHeight and select the
high layer for acceptance if FE adaptive streaming would normally choose a lower layer at a small display size.
Verify `battle-camera` and `battle-audio` in `bom-arena-live`, multiple consecutive matches, KO/rescue, reconnect
and A/V sync. Exact FPS, GPU utilization and native encoder operation require VPS measurements.

For an explicit temporary CPU fallback, set hardware=0 and encoder=SOFTWARE and restart; this fails GPU acceptance
but no longer disconnects because of the old policy bug. Keep other profile/UI/audio settings unchanged.

Rollback: stop the new renderer, move its folder aside, restore `bom-renderer-before-20261119` to the original
path and start through the same process manager. The original env and FFI remain in that backup.

## Local validation

- 124 real HUD checks: all 50 exact 2× sprites, dynamic values, avatar/status icons, unsqueezed geometry,
  crop widths, readable rescue counts, FE bottom inset, zero-HP ownership and next-match reset.
- Actual GPU previews at 2560×1440, 1920×1080 and 960×540; shader/VFX preview and restoration: 33 checks.
- 9 profile/encoder-policy checks, including hardware=0 OpenH264 continuity and hardware=1 rejection.
- Existing video/audio/token/orientation: 147 checks; GPU ring ownership/order/disposal: 38 checks.
- Existing status/heal/pool/KO lifecycle: 79 checks; damage/event/state model: 2,095 assertions.
- Shell syntax and 5 launcher/config tests passed. No production credentials or JWT were staged.
- Local GPU is Radeon RX 570/D3D11. These checks do not certify VPS NVIDIA encode, network reconnect,
  60 FPS, received 1440p resolution, or end-to-end audio/video sync.

[New HUD and preserved toon/VFX preview](Previews/BomUIv2-20261119-720.png).
The local commit also includes the previously uncommitted BOM core/SDK support needed to build this renderer;
unrelated showcase/scene-recovery changes and host credentials are excluded.

## Release artifact

- Linux Player build and package verification: PASS; 0 C# compiler errors and 0 shader errors.
  Existing Unity/package warnings remain. Source scene hashes are unchanged.
- Folder: `Builds/BomRenderer-Linux-UIv2-1440p-20261119`.
- ZIP: `Builds/BomRenderer-Linux-UIv2-1440p-20261119.zip`, 226 files, 263,886,814 bytes (251.66 MiB).
- SHA256: `2bde0bdf3a4723b0020dc375a36e50e2648eb165a7ebecea31178d305324aa3a`.
- Build log, checks and detailed release verification: `Logs/BomUiV2_20261119`.
- Private configuration and Burst DoNotShip symbols are excluded from the release ZIP.
