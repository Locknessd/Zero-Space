# RTX 3070 renderer: 720p60 / H.264 NVENC

Updated 2026-11-14 (Asia/Saigon). Target, not a measured VPS result:
1280x720, 60 rendered/captured/sent FPS, maximum video bitrate 4,500,000 bit/s, NVIDIA H.264 encoder.
Room `bom-arena-live`, tracks `battle-camera` and `battle-audio` remain unchanged.

## Findings and implementation

- Old profile/example selected 30 FPS, VP8 and AUTO. libvpx is expected for VP8; it is not H.264 NVENC.
- The old source allowed one pending GPU request. A 95 ms completion latency caps that design near 10.5 captures/s.
  That measurement was request-to-callback latency, not proof of a synchronous 95 ms CPU stall.
- The new source has 8 independent persistent RGBA buffers and RenderTextures, configurable from 2 to 8.
  Each slot remains owned until its own callback. No reuse/disposal while a GPU write is pending.
  Eight 720p RGBA CPU buffers use about 28.1 MiB; GPU textures use a similar amount, excluding driver staging.
- Submit only the newest completed frame. Discard superseded, expired and out-of-order frames; never repeat frames.
  Timestamps use capture time on a monotonic clock anchored to Unix time. Default age limit is 150 ms.
  This accommodates a 95 ms asynchronous delay without an unbounded queue; it does not fix a slow driver.
- No ReadPixels/GetPixels/Apply/EncodeToPNG/WaitForCompletion/WaitAllRequests in runtime capture.
  Pending slots release themselves after completion on reconnect/dispose. Editor tests wait only to inspect GPU bytes.
- Standalone targetFrameRate=60, vSyncCount=0. Scheduling uses unscaled real time and skips missed ticks.
  Actual SDK DegradationPreference.MaintainFramerateAndResolution prevents automatic resolution/FPS adaptation;
  WebRTC can still drop frames for resource/network limits. Check actual outbound width/height and viewer frames.
  No physics interval, timeScale, animation duration, battle, Socket.IO, scene or prefab changes.
- Final Game View/HUD capture and existing orientation are preserved; the camera target is unchanged.
  Pixels still travel GPU -> CPU -> native RTC -> NVENC input. This is not zero-copy.
- Game audio capture, bounded PCM buffering and existing PipeWire/Pulse configuration are retained.

## Actual SDK and NVENC enforcement

Unity package 2.1.1; pinned FFI `livekit-ffi@v0.13.2` in version.ini (source tag `livekit-ffi/v0.13.2`).
Installed Linux plugin SHA256: `b0e3b91dcf42b486045b6acca4863b132e3c4d114d5701b5759c7661c04ea1eb`.
Real API: TrackPublishOptions.VideoCodec=H264, VideoEncoder=EncoderBackendNvenc,
VideoEncoding.MaxBitrate=4500000, MaxFramerate=60. The installed native binary contains NVIDIA H.264 code.
It requires libcuda.so.1, libnvidia-encode.so.1 and a usable driver/NVENC session.

The pinned [encoder factory](https://github.com/livekit/rust-sdks/blob/livekit-ffi/v0.13.2/webrtc-sys/src/video_encoder_factory.cpp)
can fall back even for an explicit NVENC preference. The publisher now examines actual outbound RTP stats:

- encoderName comes from EncoderImplementation; codec comes from RTP codec ID/actual publication MIME.
- hardwareEncoding=true requires encoded frames, H.264 and recognized NVIDIA/NVENC implementation evidence,
  without contradictory power-efficiency information. An environment setting never counts as proof.
- A reported wrong/software encoder stops the publisher. Unknown evidence after 20 seconds of reported encoding
  also stops it. No automatic retry loop for this configuration failure; fix the host and reconnect/restart.
  Gameplay and Socket.IO continue. No Application.Quit was added.
- Before a subscriber triggers encoding, unknown is correct. Missing stats do not count as NVENC success.
  The managed guard runs after stats arrive; it cannot prevent every transient CPU-encoded frame in native code.
  The current FFI has no strict encoder-only factory switch. No native plugin/protocol was replaced.

The [pinned NVIDIA implementation](https://github.com/livekit/rust-sdks/blob/livekit-ffi/v0.13.2/webrtc-sys/src/nvidia/h264_encoder_impl.cpp)
reports NVIDIA H264 Encoder, hardware acceleration and I420 input. The installed Unity raw-frame API does not
import GPU textures. A GPU-only path requires native graphics/CUDA interop and a compatible native source or
pre-encoded publisher. Passing a texture handle as a CPU pixel pointer is not valid.

## Files changed

- Runtime: LiveKitFrameSource.cs; LiveKitPublisher.cs, .Video.cs, .Performance.cs, .Statistics.cs,
  .Encoder.cs (new), .Credentials.cs, .Connection.cs.
- Build: Assets/Editor/BomRendererBuild.cs includes the new startup/configuration helpers.
- Validation: BomNvencReadbackValidation.cs (new), LiveKitPublisherValidation.cs,
  LiveKitPublisherOrientationValidation.cs, BomStreamingLocalTest.Run.cs.
- Host: Tools/BomRenderer/renderer.env.example, run-renderer.sh, inspect-renderer-gpu.sh;
  start.sh, load-renderer-env.sh, update-renderer-env.py (new), tests/test_renderer_config.py (new).
- Docs: this guide, BOM_RTX3070_VALIDATION.json, BOM_RENDERER_DEPLOY.md, BOM_GPU_AUDIO_AUDIT.md.
- No filled renderer.env was found locally. No VPS file, authentication value or secret was edited.

## Linux build

Unity 6000.4.0f1 + Linux Build Support (Mono), graphical Linux x86_64 Player.
Tools -> Streaming -> BOM -> Build Linux Renderer; output `Builds/BomRenderer-Linux-NVENC-20261114`.
The menu includes LoadingScene/BattleScene and explicitly selects OpenGL Core for VirtualGL.
Do not use Dedicated Server. A fresh Player is necessary for the ring/encoder policy changes.

With the Editor closed, equivalent batch build:

```powershell
& 'D:/Unity Hub/6000.4.0f1/Editor/Unity.exe' `
  -batchmode -quit -projectPath 'D:/Unity/ZeroSpace' `
  -executeMethod BomRendererBuild.BatchLinux `
  -bomBuildOutput 'D:/Unity/ZeroSpace/Builds/BomRenderer-Linux-NVENC-20261114' `
  -logFile 'D:/Unity/ZeroSpace/Logs/BomNvencLinuxBuild.log'
```

Here batchmode/quit apply only to building. Do not run the Player with -quit/-nographics/-nosound.
Deploy the complete executable, UnityPlayer.so, *_Data/native plugins, scripts and examples together.
Changing only env on the old 2026-11-13 build does not implement the new ring/encoder guard.

## VPS update, with private configuration preserved

Run as the existing renderer user. Stop the old instance through its supervisor first.
Upload the complete new build into `/workspace/bom-renderer.next`, excluding private configuration.
Keep a previous release for rollback; never replace libraries beneath a running Player.

```bash
cd /workspace
release_stamp=$(date -u +%Y%m%dT%H%M%SZ)
test -d bom-renderer.next
test -f bom-renderer.next/BomRenderer.x86_64
previous_release="/workspace/bom-renderer.previous-$release_stamp"
mv -- /workspace/bom-renderer "$previous_release"
mv -- /workspace/bom-renderer.next /workspace/bom-renderer
cd /workspace/bom-renderer
if [ -f "$previous_release/renderer.env" ]; then
  install -m 600 "$previous_release/renderer.env" ./renderer.env
fi
if [ -f "$previous_release/BomRenderer.local.json" ]; then
  install -m 600 "$previous_release/BomRenderer.local.json" ./BomRenderer.local.json
fi
python3 ./update-renderer-env.py --path ./renderer.env
chmod +x BomRenderer.x86_64
bash -n run-renderer.sh start.sh load-renderer-env.sh
```

For JSON-only deployments without env: `cp renderer.env.example renderer.env; chmod 600 renderer.env`, retain JSON.
Do not copy the example over an existing env. The updater changes only video/capture/VirtualGL/IME keys,
preserves authentication/XAUTHORITY/unrelated keys and existing DISPLAY/PULSE values, and adds missing host defaults.
It saves an owner-only backup and never prints credentials. Inspect whether preserved host values are still correct.
Config accepts literal KEY=VALUE, optional export and surrounding quotes. Shell expansions/command substitutions
or inline shell scripts in renderer.env are intentionally not executed. Inline comments after values are supported.

Target configuration (already in the repository example):

```ini
LIVEKIT_VIDEO_WIDTH=1280
LIVEKIT_VIDEO_HEIGHT=720
LIVEKIT_VIDEO_FPS=60
LIVEKIT_VIDEO_BITRATE_KBPS=4500
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=NVENC
LIVEKIT_REQUIRE_HARDWARE=1
LIVEKIT_READBACK_RING_SIZE=8
LIVEKIT_MAX_FRAME_AGE_MS=150
LIVEKIT_AUDIO_ENABLED=1
BOM_RENDERER_USE_VIRTUALGL=1
BOM_RENDERER_VGL_DISPLAY=egl0
DISPLAY=:20
PULSE_SERVER=unix:/run/user/1001/pulse/native
PULSE_SINK=bom_stream
SDL_IM_MODULE=none
XMODIFIERS=@im=none
```

start.sh delegates to run-renderer.sh with the same environment/instance lock. Retain the working PipeWire server.
No physical microphone, audio-server replacement or systemd requirement is introduced.
If the VPS's old custom start.sh exports additional driver/audio paths, migrate those literal values to env first;
the old release backup retains its script. Convert shell-expanded env values to actual paths for the literal loader.

## Host checks and launch

```bash
cd /workspace/bom-renderer
source ./load-renderer-env.sh
bom_load_renderer_env ./renderer.env
nvidia-smi --query-gpu=name,driver_version,memory.total --format=csv
DISPLAY=:20 vglrun -d egl0 glxinfo -B
ldconfig -p | grep -E 'libnvidia-encode.so.1|libcuda.so.1|libGLX_nvidia'
test -S /run/user/1001/pulse/native
pactl info
pactl list short sinks
bash ./observe-renderer.sh
```

Use the same user as the audio socket; sudo can switch the Pulse session. Verify RTX 3070 in Unity Graphics logs
and the actual GL route. Do not assume driver 580.159.03 satisfies the native NVENC API: inspect initialization logs.
Missing driver libraries require NVIDIA container capabilities at creation: compute,utility,graphics,display,video.
Exporting them in an existing container does not mount libraries. Do not install a conflicting kernel driver inside it.
See [NVIDIA driver capabilities](https://docs.nvidia.com/datacenter/cloud-native/container-toolkit/latest/docker-specialized.html).
On multi-GPU hosts, GL and NVENC can select different devices; check the actual process.

## Runtime verification, with an active FE viewer

```bash
cd /workspace/bom-renderer
bash ./inspect-renderer-gpu.sh
nvidia-smi pmon -s u -c 10
nvidia-smi dmon -s u -d 1 -c 60
grep -E '\[StreamingPerf\]|\[StreamingWebRTC\]|step=(Graphics|Profile|Audio.Published)' logs/Player.log | tail -n 40
```

Measure at least 5 minutes across several matches, with an FE viewer connected:

| Log metric | Meaning |
|---|---|
| renderFps | Unity renderedFrameCount delta / elapsed real time |
| captureFps | New GPU readback requests / elapsed time |
| readbackMs | Request-to-callback latency, including scheduling delay |
| readbackBlockingMs | CPU duration of Blit + request submission, with no explicit GPU wait |
| captureCopyMs | CPU duration of screenshot/HUD copy and letterboxing |
| ffiSubmitMs | Native raw-frame submission/conversion CPU duration |
| encodeFps / streamFps | Actual WebRTC framesEncoded / framesSent deltas; not browser decoded FPS |
| encoderName / codec | Actual implementation / negotiated MIME |
| hardwareEncoding | true/false/unknown based on evidence, never just a configured preference |
| busyDrops / readbacksInFlight | Ring-full drops / bounded outstanding requests |
| staleDrops / supersededDrops | Expired/out-of-order / completed older frames discarded |
| sentKbps | Measured RTP bytes delta; 4500 Kbps is a configured ceiling |
| gpuName | Unity SystemInfo, corroborate with nvidia-smi |

Acceptance requires NVIDIA H.264 evidence, render/encode/sent/viewer decoded FPS near 60, stable ring-full drop rate,
no recurring large readbackBlockingMs/captureCopyMs, low viewer delay and audible synchronized game audio.
If readbackMs stays 95 but blocking is low, investigate driver/VirtualGL/GPU scheduling, not a fictitious CPU wait.
Do not increase the ring beyond 8 or queue old frames to disguise overload. Static images may use much less bitrate.
GPU utilization alone is not encoder proof. Viewer decoded FPS is required to establish delivered 60 FPS.

FE must attach battle-audio and handle autoplay. Check PCM peak/callbacks, remote audio packets and audible output.
Native audio sample clock and video capture timestamps are retained; end-to-end A/V sync still needs a browser test.
Test late join, consecutive matches, network loss/recovery and full renderer restart.

## Validation limits and rollback

Source/Editor/build results: BOM_RTX3070_VALIDATION.json. Development GPU is Radeon RX 570/D3D11.
Final local test decoded 1280x720 video and received audio in both full reconnect passes, with two publications.
Native SDK logged one negotiation "wrong state: closed" message during teardown, as in the earlier baseline;
it is recorded rather than suppressed. Both media/old-handle checks passed. Investigate it if seen during streaming.
No SSH access, VPS driver change, RTX 3070/NVENC test, remote FPS result or browser sync measurement was available.
The user's old numbers (render 30, completion ~95 ms, stream ~10, libvpx) are the only VPS baseline.
Do not infer achieved 60 FPS or NVENC from compilation, configured values or a successful publish acknowledgement.

Rollback: stop the new instance, restore the entire saved previous release plus its matching private config,
then start through its launcher. Never mix Data/plugins/UnityPlayer.so between releases.
An intentional temporary software diagnostic requires explicitly selecting VP8 + SOFTWARE; it fails NVENC acceptance.
Changing only LIVEKIT_REQUIRE_HARDWARE cannot bypass the NVENC encoder guard.

Re-run host configuration tests from the repository using `python3 Tools/BomRenderer/tests/test_renderer_config.py`.
On Windows set BOM_TEST_BASH to a Git Bash executable first. Editor menu:
Tools -> Streaming -> BOM -> Validate NVENC Policy and GPU Ring (Offline).
