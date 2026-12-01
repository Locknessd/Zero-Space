# BOM NVENC simulcast 1080p / 720p / 480p — 2026-11-23

Status: **PENDING VM VALIDATION**. Source and offline validation cannot prove native compilation,
NVIDIA encoding, LiveKit transport, frontend FPS, or stable combat performance on Ubuntu.
No production service, credential, GPU driver or installed production plugin was changed locally.

## Production contract

| Layer | Encoded dimensions | FPS target | Initial bitrate target |
|---|---|---:|---:|
| High | 1920×1080 | 60 | 6500 kbps |
| Medium | 1280×720 | 60 | 2500 kbps |
| Low | 854×480 | 60 | 1000 kbps |

`Tools/BomRenderer/stream-profile.json` is the packaged contract. Bitrates are configurable targets;
WebRTC bandwidth estimation, congestion control, dynacast and hardware capacity still apply.
The first setup of this release explicitly migrates only public video settings to this table and records
`BOM_STREAM_PROFILE_ID`. Credentials, room/identity, display, audio and backend settings are retained.
Subsequent setup preserves custom bitrates when low < medium < high. Previous release/config remain intact.
The lower layer is always 480p. Production startup rejects SOFTWARE, AUTO, single-layer and 360p profiles.

Native policy ABI remains **1**, simulcast ABI remains **2**. ABI v2 already accepted both 360p and 480p;
the old setup's association of 480p with ABI v1 was incorrect. No downgrade is performed.
`livekit_bom_simulcast_480_contract_v1` and pipeline metrics ABI1 are additive capabilities.

## Source findings and implementation

Confirmed source mismatch: Unity/default tools selected 360p, while old deployment verification accepted
ABI v1/480p. Old health success needed only high-layer frames; it could not establish all three layers.
These paths now agree on 1080/720/480 and require all three distinct negotiated RIDs in one recent
stats batch/source epoch/SID, positive encoded/sent counter deltas, H264 and NVIDIA hardware evidence.
No fixed f/h/q RID naming is assumed. `healthy` is outbound activity, not stable60 or frontend acceptance.

Confirmed rounding risk: pinned LiveKit scales 1080→480 by2.25, giving width853.333. Signaling truncated
this to853. The native patch advertises854 and adjusts the low-layer codec before the existing
SimulcastEncoderAdapter initialization. Existing adapter scaling is reused; no extra frame queue or
GPU readback is added. Exact encoded854×480 remains a mandatory runtime check, not a claimed result.

Pinned upstream: `7f3ddc08bda60e318d4acdd1625b0723ac6c009f`. Full upstream source and protocol/libyuv
submodules are included as SHA256-checked archives in `Tools/BomRenderer/Native/Source`, with matching
patches, probes, NVIDIA encoder source and build scripts. Cargo crates and the pinned precompiled
WebRTC dependency still download on a fresh VM. This is not an offline toolchain/driver bundle.

No validated current-policy Linux native binary is available locally. The packaged FFI is explicitly
bootstrap. Setup first probes an existing candidate copied into staging. An incompatible candidate is
rebuilt from the bundled source on the VM, then checked for ELF ABI/glibc/dependencies/eager loading,
required exports, policy, exact480 contract and three simultaneous H264-capable NVENC sessions.
Only then is the staged plugin installed. Prior plugins are backed up outside Unity scan directories.
Setup alone never starts Unity or publishes. NVENC_REQUIRED has no silent software fallback.

## FPS investigation

The previous VM evidence supplied by the user confirms NVENC worked at approximately3.3–3.7ms.
It does not identify the cause of later intermittent0FPS or prove this release's three layers work.
Overall GPU utilization below100% cannot exclude a saturated CPU thread, conversion, driver/readback
latency, dispatch, NVENC session pressure, bandwidth adaptation, paused layers or frontend freezes.

Pipeline measured separately:

```text
Unity renderFps → captureFps / readback p50,p95,p99 / readbackBlockingMs
→ FFI submitted FPS + ffiSubmitMs
→ nativeConversionFps / cpuColorConvertMs (existing allocation + RGBA→I420)
→ nativeDispatchFps / nativeDispatchMs (source.capture_frame, not encode time)
→ per negotiated RID encodeFps / encodeMs / framesEncoded delta
→ per RID streamFps / framesSent delta / bitrate / RTT / loss / qualityLimitation
→ browser received / decoded / rendered FPS / freezes / jitter buffer
```

CPU conversion and dispatch counters use monotonic atomics/timing at existing boundaries; no new queues,
buffer ownership changes, synchronous GPU waits or per-frame managed logging were introduced.
The pipeline still transfers GPU→CPU and uploads I420 to CUDA; it is not zero-copy. Dispatch queue depth
and delay remain unavailable; do not relabel dispatch duration as encoder queue time.
Means are per log window; lifetime maxima are labeled explicitly. `gpuFrameMs=0` is unavailable data.
Existing 5s metrics include frame-time percentiles, GC, audio, capture age/drops and VFX markers.
Counters ending Window are deltas; other drop counters are cumulative.

Interpret zero encode with `active`, quality limitation, upstream counters and subscriber state.
No subscribers/dynacast can pause lower layers. Use real subscribers selecting each quality to exercise all
three simultaneously; do not disable congestion control or keep sending repeated old frames to fake60FPS.
Readback >150ms can trigger the existing stale-frame policy; this is a hypothesis until correlated logs.

## Build and deploy

Unity6000.4.0f1 with Linux Mono support: **Tools → Streaming → BOM → Build Linux Renderer**.
Choose a fresh output directory. Build copies the entire tools tree/source bundles, manifest and adjacent ZIP.
Use **Tools → BOM Renderer → Deploy to VPS** and the matching self-contained Windows SSH worker.
Verify SSH fingerprint. Upload/setup is staged; activation stops the old known publisher, switches release,
starts and checks health, preserving rollback. Unknown legacy supervisors must be stopped explicitly first.
No new VM/GPU model is hardcoded. Ubuntu22.04/glibc2.35 and24.04 require actual dependency/ABI checks.
Provider must supply working NVIDIA driver/passthrough; setup does not install/replace drivers.

Manual commands below are for the NEW staged release with private config already copied, after authorized
publisher handover. For updates prefer Editor deployment to retain the original release automatically.

```bash
cd /workspace/bom-renderer
sudo bash ./setup-vps.sh
sudo bash ./run-game.sh
sudo bash ./check-status.sh --wait 120
```

Setup auto-builds matching FFI if needed. If an old explicit build-root override exists, choose a new one:

```bash
sudo env BOM_FFI_BUILD_ROOT=/root/bom-livekit-ffi-simulcast480-v2 CUDA_HOME=/usr/local/cuda-12.8 \
  bash ./setup-vps.sh
```

Native-only checks (do not run session probes while the publisher is active; extra sessions can fail limits):

```bash
python3 Tools/BomRenderer/Native/verify-plugin-abi.py --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so
python3 Tools/BomRenderer/Native/verify-simulcast-plugin.py --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so
python3 Tools/BomRenderer/Native/verify-nvenc-plugin.py --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --sessions 3
```

## Mandatory actual VM acceptance

With viewers selecting all three qualities and combat running, collect a fresh60s directory:

```bash
cd /workspace/bom-renderer
stamp=$(date -u +%Y%m%dT%H%M%SZ)
python3 Tools/BomRenderer/collect-vfx-performance.py --renderer-dir "$PWD" --seconds 60 --out "logs/simulcast-$stamp"
sudo bash ./check-status.sh --wait 120
nvidia-smi --query-gpu=name,driver_version,utilization.gpu,utilization.encoder,memory.used --format=csv
grep -E 'step=(Profile|Simulcast|Encoder.Selected)|StreamingPerf|StreamingWebRTC|StreamingLayers|CombatVfx|VfxWindow' logs/Player.log | tail -n 120
```

Expect Profile1080/60/H264/backendNvenc; SimulcastABI2/low854×480/targetbitrates6500,2500,1000.
In **one statsBatch/SID/sourceEpoch**, three distinct non-empty negotiated RIDs must each show:

- Exact1920×1080,1280×720,854×480 dimensions.
- NVIDIA H264 encoder, hardwareEncoding=true, selectedBackend=EncoderBackendNvenc, codec=video/H264.
- Valid positive `encodedInWindow` and `sentInWindow`, advancing `framesEncoded` and `framesSent`.
- Sustained encode/outbound FPS near60 under available bandwidth, not just one positive window.

`StreamingLayers allThreeNvencActive=True` and all three status rows `active-nvenc` must corroborate logs.
Session probes/ABI pass alone are insufficient. `pending-media`, absent/paused layer,853width or360p is not acceptance.
Record idle, normal combat, heavy VFX, multiple sequential matches, reconnect and audio quality.
Compare FPS/frame-time p50/p95/p99/drops, capture/convert/dispatch/encode times and network metrics at the same UTC.
Use `pidstat` when installed; collector records CPU/cgroup quota and available NVIDIA metrics without changing services.

FE source is unavailable. Load `Tools/BomRenderer/fe-inbound-diagnostics.js` into the actual integration and run
`bomMeasureInbound(actualPeerConnection, actualVideoElement, 60)`. Also save chrome://webrtc-internals.
Require actual decoded dimensions/FPS, rendered callbacks, framesDropped, freezeCount and jitterBufferDelay.
Do not infer frontend60FPS from sender60FPS or nativeNVENC probes.

## Rollback

Do not mix new tools into the old Player. Retain the entire prior release and private configuration.
The one-click transaction restores the previous release on required health failure. If a running release
performs worse, use the complete managed rollback in `BOM_ONE_CLICK_DEPLOY.md`: stop the exact managed
process, switch the stable symlink to `release.json.previous`, then start that previous release's scripts.
Native-only install failure restores the previous library/audit files automatically; its backup is retained.
Never restore a library from `*_Data/Plugins` backup subfolders or run two publishers during rollback.

Local compile/package/test results are recorded in the final handover. New actual Ubuntu native compilation,
three-layer NVENC throughput, frontend decode and stable combat60FPS remain **PENDING VM VALIDATION**.
