# NVENC VM source audit — 2026-11-21

Branch: `feat/vast-vm-nvenc-h264-simulcast`, based on restoration commit
`ab4fd48c6635509d9887b1d1366fd5cd048dd028`.

## Exact compatible versions

| Component | Audited version |
|---|---|
| Unity | 6000.4.0f1, Linux x86_64 graphical Player |
| Unity LiveKit package | 2.1.1, `Assets/client-sdk-unity-main/package.json` |
| FFI | 0.13.2, SDK `version.ini` |
| Rust SDK revision | `7f3ddc08bda60e318d4acdd1625b0723ac6c009f`, tag `livekit-ffi/v0.13.2` |
| Rust crates | livekit 0.9.7; libwebrtc 0.3.54; webrtc-sys 0.3.51 |
| WebRTC native artifact | `webrtc-a545de4`, pinned in `webrtc-sys/build/src/lib.rs` |
| Rust toolchain | 1.97.1, upstream `rust-toolchain.toml` |

The audit read exact Git objects from that revision, rather than assuming current upstream APIs.
No SDK upgrade, new protobuf schema, regenerated C# binding or architecture replacement is required.
Reference: [pinned Rust SDK](https://github.com/livekit/rust-sdks/tree/7f3ddc08bda60e318d4acdd1625b0723ac6c009f).

## Actual backend path

1. `LiveKitPublisher.Backend.cs` parses `LIVEKIT_VIDEO_ENCODER` into three explicit modes.
   `PrepareEncoderBackend` calls native capability/policy probes and selects the real SDK enum.
2. `LiveKitPublisher.Video.cs::CreatePublishOptions` sets `TrackPublishOptions.VideoEncoder`.
   The SDK already defines Auto/Software/Nvenc in its existing protobuf bindings.
3. `livekit-ffi/src/room_apis/conversion/room.rs` converts that field to Rust publish options.
4. `libwebrtc/src/rtp_sender.rs::VideoEncoderBackend` contains `Nvenc` and `list_available()`.
5. `webrtc-sys/src/video_encoder_factory.cpp::InternalFactory::Create` selects the tagged
   `x-livekit-video-encoder-backend`. Upstream can fall back when a requested backend is unavailable.
   `CreateVideoEncoderFactory` wraps the internal factory with `SimulcastEncoderAdapter`.
6. `webrtc-sys/build.rs` conditionally compiles the actual NVIDIA encoder, CUDA context,
   NvCodec and lazy CUDA/NVCUVID bindings when `CUDA_HOME/include/cuda.h` exists.
   The compile define is `USE_NVIDIA_VIDEO_CODEC`; a runtime env label alone cannot enable it.
7. `webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp::ProbeNvencSupport` checks CUDA,
   NVIDIA API compatibility and opens an actual NVENC session.
8. `webrtc-sys/src/nvidia/h264_encoder_impl.cpp::NvidiaH264EncoderImpl::InitEncode`
   constructs `NvEncoderCuda`, configures low-latency H264/CBR and calls `CreateEncoder`.
   `Encode` converts to I420 and uploads to CUDA. `GetEncoderInfo` reports
   `NVIDIA H264 Encoder` and `is_hardware_accelerated=true`.

The compatible NVIDIA backend already exists in this pinned source. Whether a particular
deployed binary compiled it, and whether the host can open sessions, are separate questions.
No evidence in this local environment proves actual VM encoding or 60 FPS.

## Minimal native changes

`Tools/BomRenderer/Native/prepare-native.py` and `patch-encoder.py` apply validated,
idempotent changes to the pinned checkout:

- Retain the working `livekit_bom_simulcast_v1` lower-layer preset ABI.
- Add a strict native factory guard for `LIVEKIT_BOM_NVENC_REQUIRED=1`, refusing CPU fallback.
- Advertise constrained-baseline H264 level 4.2 (`42e02a`), sufficient for 1080p60 macroblock rate;
  ordinary WebRTC/receiver negotiation still applies.
- Add real NVENC initialization/failure diagnostics and an atomic failure counter.
- Add concurrent temporary H264 session probes, with cleanup of sessions/context/library handles.
- Make `CUDA_HOME` a Cargo build-script invalidation input.

New additive Rust exports: `livekit_bom_nvenc_v1`, `livekit_bom_encoder_policy_v1`,
`livekit_bom_nvenc_sessions_v1`, `livekit_bom_nvenc_failures_v1`.
`livekit_ffi_initialize/request/drop_handle` and existing protobuf wire messages are unchanged.
Policy ABI v1 is a compatibility marker, not proof of hardware activity.

Native exception counters cause strict publishing to stop clearly. AUTO logs and drains the
old room before software reconnect; SOFTWARE preserves upstream OpenH264 settings/threading.
Native initialization and encoding errors share the counter; logs retain the actual reason.

## Layers, capture and ownership

`bom_simulcast.rs` supplies low 854x480/1400 Kbps and medium 1280x720/3500 Kbps presets;
Unity supplies high 1920x1080/4500 Kbps. All are capped at 60 FPS.
Upstream `livekit/src/room/options.rs::into_rtp_encodings` maps ascending presets to
`q=low`, `h=medium`, `f=high`, then reverses the sender list. Scale factors are derived
from the short edge: 2.25, 1.5, 1.0. Actual low width may round to 853/854.
Neither settings nor ABI tests establish active layers: confirm actual per-RID stats on the VM.
NVENC initialization of the actual rounded low resolution is also a required runtime check.

The existing `LiveKitFrameSource.cs` and SDK `RtcVideoSource` are unchanged:
eight persistent owned RGBA async readback slots, monotonic capture timestamps,
newest-completed-frame submission and bounded dropping; no new per-frame capture allocation.
The CPU RGBA-to-I420 conversion and CPU-to-CUDA upload remain. No zero-copy claim is made.
Unity graphics settings, render scale, audio source/timing, gameplay and scene sources are preserved.

## Binary provenance

The local SDK bootstrap `.so` SHA256 is
`b0e3b91dcf42b486045b6acca4863b132e3c4d114d5701b5759c7661c04ea1eb`.
It lacks the custom BOM simulcast/policy exports. The Player ZIP includes this bootstrap
library until mandatory Linux setup replaces it with the matching newly built library.

The user reports a working deployed software `.so` SHA256 of
`38efc2ddc02f07e0b44189d23da1985c224da2f1e10816e6be1d9663c8a808db`.
That binary is not available locally and has not been compared, replaced or declared equivalent.
New builds record upstream HEAD, Cargo.lock hash, toolchain, patch hashes and output SHA256
in `liblivekit_ffi.build.json`. Build provenance does not establish hardware encoding.
