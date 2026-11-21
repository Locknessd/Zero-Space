# Deploy NVIDIA H264 to a separate Vast.ai VM

Date: 2026-11-21. Hardware/FE acceptance: **PENDING**.
This migration does not change or deploy to the existing Docker production instance.
Ubuntu 22.04/glibc 2.35 and 24.04/glibc 2.39 require actual host/dependency/plugin ABI checks.
For the existing Ubuntu 22.04 VM, use [the native-only replacement guide](NVENC-UBUNTU2204-DEPLOY.md).
It preserves renderer.env and the existing Unity build. Preserve the saved OpenH264 release.

## Artifacts and compatibility

- `BomRenderer-Linux-NVENC-VM.zip`: fresh Unity 6000.4.0f1 graphical Linux Player.
- `BomRenderer-NVENC-Native-Tools.zip`: matching root scripts, full `Tools/BomRenderer/`, documentation.
- `NVENC-SOURCE-AUDIT.md`: exact pinned SDK/FFI, ABI changes and pipeline.
- `NVENC-TEST-RESULTS.md`: local evidence versus pending VM acceptance.

Extract both ZIPs into the same new staging directory. Root `setup-vps.sh` is the entry
point; `Tools/BomRenderer/Native` contains build helpers, not another running renderer.
The Player ZIP contains a bootstrap stock FFI, NOT a precompiled new NVENC plugin.
Linux native compilation and setup below are mandatory before starting this Player.
The new C# selection/diagnostics/ABI calls require this rebuilt Player; copying only
the `.so` into an arbitrary old Player is not the complete migration.

To rebuild later, install Linux Build Support (Mono) for Unity 6000.4.0f1, then use
`Tools > Streaming > BOM > Build Linux Renderer` and select a new output directory.
This builds LoadingScene/BattleScene with the graphical Player subtarget and OpenGLCore.
For unattended builds, close the Editor for this project first, then run in PowerShell:

```powershell
& 'D:/Unity Hub/6000.4.0f1/Editor/Unity.exe' -batchmode -quit `
  -projectPath 'D:/Unity/ZeroSpace' -executeMethod BomRendererBuild.BatchLinux `
  -bomBuildOutput 'D:/Unity/ZeroSpace/Builds/BomRenderer-Linux-NVENC-VM' `
  -logFile 'D:/Unity/ZeroSpace/Logs/NvencVm-build.log'
```

Batchmode/-quit above apply to the Editor build command only. Runtime Player must
remain graphical and persistent. Bundle the matching native tools/docs with each release.

## VM prerequisites

Do not reinstall NVIDIA drivers based only on an encode failure. First verify the
host VM exposes a working GPU, graphics display and encoder sessions.
Prepare build tools in the VM image: Git, Python 3.10+, rustup, Clang/Clang++ 21,
CMake, pkg-config, protoc, binutils, util-linux/flock, GLib/JPEG development libraries,
FFmpeg with h264_nvenc, and optionally sysstat for pidstat. Typical Ubuntu packages
are `build-essential git python3 cmake pkg-config protobuf-compiler libglib2.0-dev
libjpeg-dev binutils util-linux ffmpeg sysstat`; install only missing packages under
your VM administration policy. Install Clang 21 from a correctly signed source/image.
Setup does not modify APT repositories, install drivers or fix missing repository keys.

The pinned upstream toolchain is Rust **1.97.1** (`rust-toolchain.toml`); rustup must
be able to obtain it. NVENC compilation additionally requires a compatible CUDA Toolkit
with `include/cuda.h`, e.g. `CUDA_HOME=/usr/local/cuda`, and runtime libcuda plus
libnvidia-encode from the VM driver. The upstream build also loads NVCUVID lazily.
If the pinned toolchain/dependencies cannot be fetched, stop and retain the build log;
do not silently change the SDK revision or overwrite the production plugin.

```bash
export PATH="$HOME/.cargo/bin:$PATH"
export CC=clang-21 CXX=clang++-21 CUDA_HOME=/usr/local/cuda
command -v cargo clang-21 clang++-21 cmake protoc pkg-config nm
test -f "$CUDA_HOME/include/cuda.h"
nvidia-smi
```

CUDA GPU ordinal 0 is selected by this pinned encoder backend. There is no fixed
RTX model, UUID or driver-version lock. On a multi-GPU VM, validate which physical
GPU actually owns encoding; merely setting a label does not select or prove it.

## Stage, preserve private configuration, and preflight

Commands below run on the NEW VM only. Upload the two ZIPs and their SHA256 sidecars
to `/workspace/releases/`. Verify with `sha256sum -c` before extraction.
Stop the VM supervisor first if one manages this Player. Never use broad `pkill Unity`.

```bash
cd /workspace/releases
sha256sum -c BomRenderer-Linux-NVENC-VM.zip.sha256
sha256sum -c BomRenderer-NVENC-Native-Tools.zip.sha256
stamp=$(date -u +%Y%m%dT%H%M%SZ)
stage="/workspace/bom-renderer-vm-stage-$stamp"
mkdir -m 700 "$stage"
unzip -q BomRenderer-Linux-NVENC-VM.zip -d "$stage"
unzip -q -o BomRenderer-NVENC-Native-Tools.zip -d "$stage"
cd "$stage"
chmod +x BomRenderer.x86_64 ./*.sh Tools/BomRenderer/Native/*.sh
```

If this VM already has a private working config, copy it without displaying it:

```bash
install -m 600 /workspace/bom-renderer/renderer.env "$stage/renderer.env"
if test -f /workspace/bom-renderer/BomRenderer.local.json; then
  install -m 600 /workspace/bom-renderer/BomRenderer.local.json "$stage/BomRenderer.local.json"
fi
```

For a fresh VM, copy `renderer.env.example` to `renderer.env`, chmod 600 and edit
privately. Supply the existing renderer credential through that file or local JSON.
Retain valid VM-specific DISPLAY, XAUTHORITY, PULSE_SERVER and PULSE_SINK; the example
`:20`, `egl0`, `/run/user/1001/pulse/native`, `bom_stream` are not guaranteed to exist
on a different VM. Keep `SDL_IM_MODULE=none` and `XMODIFIERS=@im=none`.
Validate audio under the actual renderer user with `pactl info` / `pactl list short sinks`.
Never copy a private env, local JSON, API secret or old incompatible `.so` into a public ZIP.

```bash
bash ./verify-vm-nvenc.sh
```

This performs actual FFmpeg 120-frame H264 NVENC encoding at 1080p60 and checks
CUDA/NVIDIA libraries. A pass proves FFmpeg access, not WebRTC operation or three-layer FPS.
If it fails with `unsupported device (2)`, stop and ask the host provider to diagnose
NVENC availability on that VM. Setup must not bypass this in NVENC_REQUIRED mode.

## Build/install matching native plugin, without starting Unity

Start with the required one-layer diagnostic, then the final three-layer profile:

```bash
bash ./setup-vps.sh --mode NVENC_REQUIRED --layers 1
python3 Tools/BomRenderer/Native/verify-nvenc-plugin.py \
  --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --sessions 1
nm -D BomRenderer_Data/Plugins/liblivekit_ffi.so | grep -E 'livekit_bom_|livekit_ffi_(initialize|request|drop_handle)$'
sha256sum BomRenderer_Data/Plugins/liblivekit_ffi.so
```

Setup uses a separate `$HOME/bom-livekit-ffi-vm-ubuntu2204-v2` checkout, recursive
submodules, pinned commit/Cargo.lock, and a separate release target. It records build
provenance beside the built library, verifies exports, checks real temporary H264
sessions, backs up the installed plugin, and replaces it atomically. It does not update renderer.env;
mode/layers options control build/probes only. The build and ABI manifests are copied beside the plugin.
It neither joins LiveKit nor starts Unity. Do not overwrite backups.
Concurrent session probes do not initialize/encode resolution-specific video.
If building fails, do not start the bootstrap Player or copy an arbitrary old library.

## Activate only on this VM after permitted handover

The production room/identity remain `bom-arena-live` / `unity-bom-arena-live`.
Starting this VM against that same backend/identity while Docker production publishes
can disconnect the existing publisher. Leave Docker untouched. For staging use an
isolated backend/room provisioned by the operator, or obtain explicit approval for
production handover first. These scripts do not perform that handover.

After stopping the VM supervisor and any existing VM Player, activate the staged directory:

```bash
if test -f /workspace/bom-renderer/stop-renderer.sh; then
  bash /workspace/bom-renderer/stop-renderer.sh
fi
backup="/workspace/bom-renderer.before-vm-$stamp"
if test -e /workspace/bom-renderer; then mv /workspace/bom-renderer "$backup"; fi
mv "$stage" /workspace/bom-renderer
cd /workspace/bom-renderer
bash ./run-game.sh
```

Run the foreground Player under the user owning the validated display/Pulse session.
If the VM genuinely uses the example setup, these values remain in private `renderer.env`:

```ini
DISPLAY=:20
BOM_RENDERER_USE_VIRTUALGL=1
BOM_RENDERER_VGL_DISPLAY=egl0
PULSE_SERVER=unix:/run/user/1001/pulse/native
PULSE_SINK=bom_stream
SDL_IM_MODULE=none
XMODIFIERS=@im=none
LIVEKIT_VIDEO_WIDTH=1920
LIVEKIT_VIDEO_HEIGHT=1080
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=4500
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=NVENC_REQUIRED
LIVEKIT_REQUIRE_HARDWARE=1
```

No `-nographics`, `-nosound`, Dedicated Server, forced software GL or match-end exit.
Root launcher keeps the renderer directory lock and appends native stderr to `logs/Native.log`.

## Validate one layer, three layers, fallback and performance

With an actual FE subscriber, measure several combat-heavy matches in aligned UTC
5-second windows. Confirm GPU name/type, render/capture/FFI rates, native session
initializations and encoded frames. Inspect curated logs locally; do not share raw credentials.

```bash
grep -E 'step=(Profile|Encoder.Selected|Simulcast)|StreamingPerf|StreamingWebRTC|EncoderRequirement' logs/Player.log | tail -n 100
grep -E '\[BOM NVENC' logs/Native.log | tail -n 60
nvidia-smi --query-gpu=name,utilization.gpu,utilization.encoder,memory.used --format=csv
nvidia-smi encodersessions
bash ./capture-vm-metrics.sh --seconds 120
```

Some driver versions do not support `encodersessions`; use `nvidia-smi dmon -s u`
and actual WebRTC stats. Overall GPU utilization alone is not encoder evidence.
Only accept hardware operation when encoderName identifies NVIDIA H264, encoded
frames increase, hardwareEncoding=true, and host encoder/session evidence agrees.
Do not relabel OpenH264 or `powerEfficientEncoder` alone as NVENC.

After one-layer validation, stop the VM supervisor/Player and enable three layers:

```bash
bash ./stop-renderer.sh
python3 Tools/BomRenderer/Native/verify-nvenc-plugin.py \
  --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --sessions 3
python3 ./update-renderer-env.py --path renderer.env --encoder-mode NVENC_REQUIRED --simulcast 1
bash ./run-game.sh
```

Expect active RIDs `f=1920x1080`, `h=1280x720`, `q=approximately 854x480`;
high/medium/low bitrate caps 4500/3500/1400 Kbps, each target <=60 FPS.
Single-layer RID may be empty. Confirm negotiated/encoded dimensions, not just config.
Validate actual low-width rounding and NVIDIA initialization on this exact SDK/GPU.
If three simultaneous encoders fail, retain logs/status/capacity and stop strict mode;
do not silently remove layers. An explicit one-layer diagnostic or SOFTWARE/AUTO is
an operator-selected fallback, not three-layer hardware acceptance.

`StreamingWebRTC` reports actual encode/stream FPS, encode time, encoded/sent counts,
RID, dimensions, bitrate, quality limitation and remote loss/RTT when available.
`encoderDroppedFrames=n/a` is deliberate: this pinned outbound schema has no reliable
encoder-input/drop counter. Capture drop counters are separate and cumulative;
calculate window deltas. GPU frame time 0 means unavailable, not zero work.
FE must independently record inbound framesReceived/Decoded/Dropped, dimensions,
getVideoPlaybackQuality total/dropped frames, packetsLost, jitter and RTC RTT via
browser WebRTC stats / webrtc-internals. FE code is unavailable locally.

For comparisons, stop the Player and change only the explicit profile, then restart:

```bash
python3 ./update-renderer-env.py --path renderer.env --encoder-mode SOFTWARE --simulcast 1
# or: --encoder-mode AUTO --simulcast 1
```

SOFTWARE needs no NVENC session and keeps OpenH264. AUTO prefers NVIDIA when the SDK
probe succeeds; logs software fallback and, after a native init error, drains the
room before software reconnect. Its software latch resets on process restart.
NVENC_REQUIRED never silently accepts CPU encoding, regardless of a legacy hardware=0 flag.
Do not edit the legacy flag alone to change modes. Compare NVENC 1-layer, NVENC 3-layer,
OpenH264 3-layer with equivalent combat, subscriber count and network conditions.
Test reconnect, idle transitions, multiple matches and graceful shutdown/audio too.

## Full rollback on the VM

Stop the VM supervisor first. Use the exact previously recorded full backup directory:

```bash
cd /workspace/bom-renderer
bash ./stop-renderer.sh
cd /workspace
failed="/workspace/bom-renderer.failed-$(date -u +%Y%m%dT%H%M%SZ)"
mv /workspace/bom-renderer "$failed"
# Replace with the real backup recorded during activation; do not guess its timestamp.
mv /workspace/bom-renderer.before-vm-YYYYMMDDTHHMMSSZ /workspace/bom-renderer
cd /workspace/bom-renderer
# Start only after restoring the approved isolated/production publishing arrangement.
bash ./run-game.sh
```

Restore the complete prior directory/config/permissions/native plugin together.
Do not run this new env updater against the old release after rollback.
No previous FFI backup is overwritten. Docker production remains outside this workflow.
