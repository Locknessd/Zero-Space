# 1080p GPU streaming - 2026-11-20

Target: maximum 1920x1080, 60 FPS, H264, 4500 Kbps. Unity graphics, battle, HUD/VFX, audio and auth are retained.
Higher resolution requests are fitted within 1920x1080. The old QHD enum value remains serialized-compatible.
The default is one video layer to avoid three concurrent encoders. Lower layers remain an explicit option.

## Implemented pipeline

Unity GPU render -> final camera/HUD texture -> GPU vertical flip -> GPU I420 packing -> bounded asynchronous
GPU-to-CPU readback -> FFI copies planar bytes -> WebRTC requests NVIDIA H264 -> LiveKit -> browser.

GPU packing uses BT.601 limited-range YUV, restores sRGB bytes after texture sampling when needed,
and supplies the existing FFI's real three-plane I420 schema. Each pending slot owns its texture, GPU buffer
and CPU array. Only the newest completed frame is submitted; capture timestamps are preserved.
Submission runs in LateUpdate to include readbacks completed during Update. No duplicate frames are generated.
At 1080p, I420 readback is 3,110,400 bytes/frame instead of RGBA's 8,294,400: a 62.5% reduction in payload.
This is a layout calculation, not a measured latency improvement. GPU-to-CPU copies still exist; no zero-copy claim.
Game logic, networking and audio/DSP remain CPU work.
The working OpenGL/VirtualGL backend is retained. Unity's GPU mesh-deformation mode excludes OpenGL;
skinning is not falsely marked GPU-enabled or changed through unsupported settings. See the
[Unity GPU deformation limitation](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/MeshDeformation.GPU.html).

## Configuration

The new updater requests NVENC even if the old host config forced SOFTWARE. It retains the existing strict
hardware policy, credentials, DISPLAY/XAUTHORITY and Pulse settings and makes a unique private backup first.

```ini
LIVEKIT_VIDEO_WIDTH=1920
LIVEKIT_VIDEO_HEIGHT=1080
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=4500
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=NVENC
LIVEKIT_PREFERRED_HW_ENCODER=nvenc
LIVEKIT_GPU_I420=1
LIVEKIT_REQUIRE_HARDWARE_RENDERING=1
LIVEKIT_REQUIRE_HARDWARE=0
LIVEKIT_VIDEO_SIMULCAST=0
```

NVENC is a real supported backend in the pinned SDK. The bundled Linux .so contains NVIDIA encoder/probe code,
but this does not prove the driver's NVENC session opens or that WebRTC chooses it on the VPS.
Non-strict mode preserves continuous video and emits a warning if software encoding is detected.
Hardware=1 still stops publishing if actual NVIDIA H264 evidence is absent; it does not manufacture NVENC support.

## Unity deployment

Build Linux x86_64 graphical Player with Unity 6000.4.0f1. No Dedicated Server, -nographics or -nosound.
This update requires rebuilding because the GPU packer and SDK's planar-buffer extension changed C# and shader code.
Upload the complete Player package after stopping the current renderer through its existing process manager.
Keep a full rollback copy of the previous Player, plugin and private env; do not overwrite the filled env with an example.

```bash
cd /workspace/bom-renderer
python3 update-renderer-env.py --path renderer.env
chmod +x BomRenderer.x86_64 *.sh
bash start.sh
```

Retain SDL_IM_MODULE=none, XMODIFIERS=@im=none, VirtualGL egl0 and the working Pulse sink/server.
The container must expose NVIDIA video/compute driver libraries. Setting NVIDIA_DRIVER_CAPABILITIES inside an
already-running renderer does not mount missing libraries; configure the container runtime if video libraries are absent.

## Optional native rebuild on the GPU VPS

Native tooling is delivered separately. No new Linux .so has been fabricated on the Windows development machine.
The existing native binary can be used first because it already contains NVIDIA code. If its NVENC path is unavailable
or H264 initialization fails, the pinned rebuild adds an actual capability probe and advertises NVIDIA H264 level 4.2
(appropriate to the 1080p60 target) instead of level 3.1. It also invalidates cached CUDA_HOME changes.

```bash
cd /workspace/bom-native-tools
export CC=clang-21
export CXX=clang++-21
export CUDA_HOME=/usr/local/cuda
bash build-linux-ffi.sh
```

The script pins FFI v0.13.2 / commit 7f3ddc08bda60e318d4acdd1625b0723ac6c009f, initializes the real Git
submodules and builds into a separate target/bom-nvenc-v1 directory. It never replaces the active plugin.
Its final probe opens the native factory's CUDA/NVENC capability path, without tokens or a LiveKit connection.
Probe success is capability evidence; active-publication stats are still required.

After stopping the renderer, install the compatible library while retaining a unique backup:

```bash
cd /workspace/bom-renderer
plugin=BomRenderer_Data/Plugins/liblivekit_ffi.so
backup="$plugin.before-nvenc-$(date -u +%Y%m%dT%H%M%SZ)"
test ! -e "$backup" && cp -p "$plugin" "$backup" && \
  install -m 755 /root/bom-livekit-ffi-build/target/bom-nvenc-v1/release/liblivekit_ffi.so "$plugin"
```

Use the actual build root if overridden. Never install over a running renderer. Keep SDK/FFI versions matched.
Native code requires Linux build dependencies listed in Native/README.md, CUDA headers and driver access.

## Verification and rollback

In another terminal after startup, run `bash inspect-renderer-gpu.sh`.
Expect Graphics NVIDIA / softwareDetected=False; Profile (1920,1080) / target 60; Video.Conversion I420_GPU /
readbackBytesPerFrame=3110400. Measure render/capture/FFI FPS and readback/submit timings over consecutive matches.
Only call NVENC active when StreamingWebRTC reports NVIDIA H264 (or an identified NVENC implementation),
hardwareEncoding=true and actual encoded/sent frames. Also measure FE received/decoded/rendered FPS.
Network, CPU scheduling and browser decoding can still cause drops; no absolute 60 FPS guarantee is claimed.

Rollback: stop the renderer, restore the matching prior Player/plugin/private env, then use the same launcher.
GPU packing can be disabled independently with LIVEKIT_GPU_I420=0; it returns to the compatible RGBA path.
Explicit SOFTWARE plus hardware=0 remains supported. Do not run the new updater when intentionally rolling back those values.
