"""Instrument the pinned conversion/OnFrame boundary without changing buffer ownership or queues."""
from pathlib import Path


def plan(root):
    path = root / "livekit-ffi/src/room_apis/server/video_source.rs"
    text = path.read_text()
    marker = "// BOM passive pipeline metrics ABI1"
    if marker in text:
        return {path: text}
    conversion = "                let buffer = colorcvt::to_libwebrtc_buffer(capture.buffer.clone());"
    dispatch = "                source.capture_frame(&frame);"
    if text.count(conversion) != 1 or text.count(dispatch) != 1:
        raise ValueError("Pinned raw video capture boundary changed; no instrumentation patch was applied.")
    text = text.replace(conversion,
                        "                " + marker + "\n"
                        "                let bom_conversion_started = std::time::Instant::now();\n" + conversion + "\n"
                        "                crate::bom_pipeline::converted(bom_conversion_started);", 1)
    text = text.replace(dispatch,
                        "                let bom_dispatch_started = std::time::Instant::now();\n" + dispatch + "\n"
                        "                crate::bom_pipeline::dispatched(bom_dispatch_started);", 1)
    return {path: text}
