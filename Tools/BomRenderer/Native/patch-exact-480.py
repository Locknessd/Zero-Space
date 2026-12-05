"""Preserve ABI v2 and correct the 1080/480 fractional-scale rounding at the existing encoder boundary."""


def plan(root, factory_text=None):
    factory = root / "webrtc-sys/src/video_encoder_factory.cpp"
    text = factory_text if factory_text is not None else factory.read_text()
    marker = "// BOM exact 854x480 before SimulcastEncoderAdapter InitEncode"
    if marker not in text:
        anchor = "    return encoder_->InitEncode(codec_settings, settings);"
        if text.count(anchor) != 1:
            raise ValueError("Pinned outer encoder InitEncode boundary changed; exact480 patch refused.")
        replacement = '''    // BOM exact 854x480 before SimulcastEncoderAdapter InitEncode
    // 1920/(1080/480) truncates to 853. Let the existing adapter scale once to an even H264 width.
    if (BomNvencRequired() && codec_settings &&
        codec_settings->codecType == webrtc::kVideoCodecH264 &&
        codec_settings->width == 1920 && codec_settings->height == 1080 &&
        codec_settings->numberOfSimulcastStreams == 3) {
      webrtc::VideoCodec exact = *codec_settings;
      for (unsigned int i = 0; i < exact.numberOfSimulcastStreams; ++i) {
        auto& layer = exact.simulcastStream[i];
        if (layer.height == 480 && layer.width >= 852 && layer.width <= 854) {
          layer.width = 854;
        }
      }
      return encoder_->InitEncode(&exact, settings);
    }
    return encoder_->InitEncode(codec_settings, settings);'''
        text = text.replace(anchor, replacement, 1)
        text += '\nextern "C" unsigned int livekit_bom_exact_480_native_v1() { return 1; }\n'
    # Resolution correctness applies to explicit SOFTWARE as well as NVENC. Update older patched caches too.
    text = text.replace("if (BomNvencRequired() && codec_settings &&", "if (codec_settings &&")
    software_export = 'extern "C" unsigned int livekit_bom_exact_480_software_native_v1() { return 1; }'
    if software_export not in text:
        text += "\n" + software_export + "\n"
    options = root / "livekit/src/room/options.rs"
    source = options.read_text()
    marker = "// BOM even480 signaling matches actual encoder contract"
    if marker not in source:
        anchor = "            width: (width as f64 / scale) as u32,"
        if source.count(anchor) != 1:
            raise ValueError("Pinned LiveKit layer signaling changed; exact480 patch refused.")
        replacement = '''            // BOM even480 signaling matches actual encoder contract
            width: if width == 1920 && height == 1080 && (scale - 2.25).abs() < 0.00001
                && std::env::var("LIVEKIT_BOM_NVENC_REQUIRED").as_deref() == Ok("1") {
                854
            } else { (width as f64 / scale) as u32 },'''
        source = source.replace(anchor, replacement, 1)
    source = source.replace('\n                && std::env::var("LIVEKIT_BOM_NVENC_REQUIRED").as_deref() == Ok("1")', "")
    return {factory: text, options: source}
