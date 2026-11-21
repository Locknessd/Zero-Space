"""Validated, additive policy/probe instrumentation for the exact pinned encoder implementation."""
from pathlib import Path


def replace_once(text, old, new, marker):
    if marker in text:
        return text
    if text.count(old) != 1:
        raise ValueError("Pinned encoder source changed: " + marker)
    return text.replace(old, new, 1)


def plan(root):
    factory = root / "webrtc-sys/src/video_encoder_factory.cpp"
    nvidia = root / "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp"
    h264 = root / "webrtc-sys/src/nvidia/h264_encoder_impl.cpp"
    build = root / "webrtc-sys/build.rs"
    factory_text = factory.read_text()
    factory_text = replace_once(factory_text, "namespace livekit_ffi {",
                                '#include "bom_nvenc_probe.inc"\n\nnamespace livekit_ffi {',
                                '#include "bom_nvenc_probe.inc"')
    anchor = "  bool requested_backend_unavailable = false;"
    guard = '''  // BOM strict policy: backend preferences alone are not a hardware guarantee.
  if (BomNvencRequired() && stripped_format.name == "H264") {
    if (requested_backend == VideoEncoderBackend::Software) {
      livekit_bom_nvenc_init_failed_native_v1("Strict factory refused software encoder creation");
      return nullptr;
    }
    requested_backend = VideoEncoderBackend::Nvenc;
  }
'''
    factory_text = replace_once(factory_text, anchor, anchor + "\n" + guard, "// BOM strict policy:")
    anchor = "  if (requested_backend_unavailable) {"
    guard = '''  // BOM refuse silent CPU fallback in NVENC_REQUIRED.
  if (requested_backend_unavailable && BomNvencRequired() && stripped_format.name == "H264") {
    livekit_bom_nvenc_init_failed_native_v1("Required NVENC factory unavailable for negotiated H264");
    return nullptr;
  }

'''
    factory_text = replace_once(factory_text, anchor, guard + anchor, "// BOM refuse silent CPU fallback")
    if "livekit_bom_nvenc_compiled_v1" not in factory_text:
        factory_text += '''
extern "C" unsigned int livekit_bom_nvenc_compiled_v1() {
#if defined(USE_NVIDIA_VIDEO_CODEC)
  return 1;
#else
  return 0;
#endif
}
'''
    nvidia_text = replace_once(nvidia.read_text(), '{"profile-level-id", "42e01f"}',
                               '{"profile-level-id", "42e02a"}', '{"profile-level-id", "42e02a"}')
    h264_text = h264.read_text()
    declaration = 'extern "C" void livekit_bom_nvenc_init_failed_native_v1(const char*);'
    h264_text = replace_once(h264_text, "namespace webrtc {",
                             '#include <cstdio>\n#include <chrono>\n' + declaration + '\n\nnamespace webrtc {', declaration)
    marker = "// BOM record real NVENC initialization/encode errors"
    if marker not in h264_text:
        catch = "} catch (const NVENCException& e) {"
        if h264_text.count(catch) < 2:
            raise ValueError("Pinned NVENC exception boundaries changed.")
        h264_text = h264_text.replace(catch, catch + "\n    " + marker +
                                      "\n    livekit_bom_nvenc_init_failed_native_v1(e.what());")
    h264_text = replace_once(h264_text,
        "  if (result != CUDA_SUCCESS) {\n    return WEBRTC_VIDEO_CODEC_ENCODER_FAILURE;\n  }",
        '  if (result != CUDA_SUCCESS) {\n'
        '    livekit_bom_nvenc_init_failed_native_v1("CUDA context activation failed during H264 init");\n'
        '    return WEBRTC_VIDEO_CODEC_ENCODER_FAILURE;\n  }',
        '"CUDA context activation failed during H264 init"')
    # Upstream catches CreateEncoder but not CreateDefaultEncoderParams, which can also throw.
    boundary = "// BOM guard preset creation and encoder initialization together"
    if boundary not in h264_text:
        start = "  encoder_->CreateDefaultEncoderParams(&nv_initialize_params_, encodeGuid,"
        end = "  try {\n    encoder_->CreateEncoder(&nv_initialize_params_);"
        if h264_text.count(start) != 1 or h264_text.count(end) != 1:
            raise ValueError("Pinned NVENC preset/init exception boundary changed.")
        h264_text = h264_text.replace(start, "  " + boundary + "\n  try {\n  " + start, 1)
        h264_text = h264_text.replace(end, "    encoder_->CreateEncoder(&nv_initialize_params_);", 1)
    anchor = '  RTC_LOG(LS_INFO) << "NVIDIA H264 NVENC initialized: "'
    diagnostic = '''  // BOM native session evidence; this is not encoded-frame or FPS evidence.
  std::fprintf(stderr, "[BOM NVENC] unixMs=%lld sessionInitialized=true codec=H264 width=%u height=%u fps=%u bps=%u\\n",
      static_cast<long long>(std::chrono::duration_cast<std::chrono::milliseconds>(
          std::chrono::system_clock::now().time_since_epoch()).count()),
      static_cast<unsigned>(codec_.width), static_cast<unsigned>(codec_.height),
      static_cast<unsigned>(codec_.maxFramerate), static_cast<unsigned>(configuration_.target_bps));
'''
    h264_text = replace_once(h264_text, anchor, diagnostic + anchor, "// BOM native session evidence;")
    build_text = replace_once(build.read_text(),
                              '    println!("cargo:rerun-if-env-changed=LK_DEBUG_WEBRTC");',
                              '    println!("cargo:rerun-if-env-changed=LK_DEBUG_WEBRTC");\n'
                              '    println!("cargo:rerun-if-env-changed=CUDA_HOME");',
                              'println!("cargo:rerun-if-env-changed=CUDA_HOME")')
    return {factory: factory_text, nvidia: nvidia_text, h264: h264_text, build: build_text}
