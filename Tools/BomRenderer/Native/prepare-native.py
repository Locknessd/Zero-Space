#!/usr/bin/env python3
"""Add exact simulcast presets, strict NVIDIA policy and probes to the pinned FFI."""
from pathlib import Path
import argparse
import shutil
import importlib.util

_spec = importlib.util.spec_from_file_location("bom_encoder_patch", Path(__file__).with_name("patch-encoder.py"))
_patch = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(_patch)
_metrics_spec = importlib.util.spec_from_file_location("bom_pipeline_patch", Path(__file__).with_name("patch-pipeline.py"))
_metrics_patch = importlib.util.module_from_spec(_metrics_spec)
_metrics_spec.loader.exec_module(_metrics_patch)
_exact_spec = importlib.util.spec_from_file_location("bom_exact_patch", Path(__file__).with_name("patch-exact-480.py"))
_exact_patch = importlib.util.module_from_spec(_exact_spec)
_exact_spec.loader.exec_module(_exact_patch)


def prepare(root):
    source = root / "livekit-ffi/src"
    lib = source / "lib.rs"
    conversion = source / "room_apis/conversion/room.rs"
    lib_text = lib.read_text()
    conversion_text = conversion.read_text()
    declaration = '#[cfg(feature = "room-apis")]\nmod bom_simulcast;\n'
    original = "simulcast_layers: default_publish_options.simulcast_layers,"
    replacement = "simulcast_layers: crate::bom_simulcast::layers(),"
    if original not in conversion_text and replacement not in conversion_text:
        raise ValueError("Pinned FFI conversion changed; refusing an unverified patch.")
    encoder_files = _patch.plan(root)
    pipeline_files = _metrics_patch.plan(root)
    factory = root / "webrtc-sys/src/video_encoder_factory.cpp"
    exact_files = _exact_patch.plan(root, encoder_files[factory])
    if declaration not in lib_text:
        lib_text += "\n" + declaration
    encoder_declaration = '#[cfg(feature = "room-apis")]\nmod bom_encoder;\n'
    if encoder_declaration not in lib_text:
        lib_text += "\n" + encoder_declaration
    pipeline_declaration = '#[cfg(feature = "room-apis")]\nmod bom_pipeline;\n'
    if pipeline_declaration not in lib_text:
        lib_text += "\n" + pipeline_declaration
    conversion_text = conversion_text.replace(original, replacement, 1)
    lib.write_text(lib_text, newline="\n")
    conversion.write_text(conversion_text, newline="\n")
    shutil.copyfile(Path(__file__).with_name("bom_simulcast.rs"), source / "bom_simulcast.rs")
    shutil.copyfile(Path(__file__).with_name("bom_encoder.rs"), source / "bom_encoder.rs")
    shutil.copyfile(Path(__file__).with_name("bom_pipeline.rs"), source / "bom_pipeline.rs")
    shutil.copyfile(Path(__file__).with_name("bom_nvenc_probe.inc"),
                    root / "webrtc-sys/src/bom_nvenc_probe.inc")
    for path, text in {**encoder_files, **pipeline_files, **exact_files}.items():
        path.write_text(text, newline="\n")
    print("Prepared simulcast, strict NVENC policy, SDK/session probes and real init diagnostics. "
          "Passive conversion/dispatch metrics added. Buffer ownership, queues and OpenH264 settings unchanged.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sdk_root", type=Path)
    prepare(parser.parse_args().sdk_root.resolve())
