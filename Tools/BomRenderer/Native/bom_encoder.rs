// Uses the actual pinned libwebrtc encoder factory, not driver visibility or an env label.
use livekit::webrtc::prelude::VideoEncoderBackend;

extern "C" {
    fn livekit_bom_nvenc_compiled_v1() -> u32;
    fn livekit_bom_nvenc_sessions_native_v1(count: u32) -> u32;
    fn livekit_bom_nvenc_failures_native_v1() -> u64;
}

/// Policy ABI version. Does not imply hardware encoding or session availability.
#[no_mangle]
pub extern "C" fn livekit_bom_encoder_policy_v1() -> u32 {
    1
}

/// Number of temporary H264-capable sessions opened simultaneously and then destroyed.
/// This does not initialize resolution-specific encoders or encode/publish any frames.
#[no_mangle]
pub extern "C" fn livekit_bom_nvenc_sessions_v1(count: u32) -> u32 {
    unsafe { livekit_bom_nvenc_sessions_native_v1(count) }
}

#[no_mangle]
pub extern "C" fn livekit_bom_nvenc_failures_v1() -> u64 {
    unsafe { livekit_bom_nvenc_failures_native_v1() }
}

/// Bit 0: native NVIDIA code compiled. Bit 1: CUDA/NVENC session probe succeeds.
/// Neither bit proves the encoder chosen by an active WebRTC publication.
#[no_mangle]
pub extern "C" fn livekit_bom_nvenc_v1() -> u32 {
    std::panic::catch_unwind(|| {
        let compiled = unsafe { livekit_bom_nvenc_compiled_v1() };
        if compiled == 0 {
            return 0;
        }
        let supported = VideoEncoderBackend::list_available()
            .into_iter()
            .any(|backend| matches!(backend, VideoEncoderBackend::Nvenc));
        1 | if supported { 2 } else { 0 }
    })
    .unwrap_or(0)
}
