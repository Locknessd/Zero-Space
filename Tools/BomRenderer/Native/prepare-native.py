#!/usr/bin/env python3
"""Add only exact simulcast presets to pinned FFI; keep WebRTC encoders unchanged."""
from pathlib import Path
import argparse
import shutil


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
    if declaration not in lib_text:
        lib_text += "\n" + declaration
    conversion_text = conversion_text.replace(original, replacement, 1)
    lib.write_text(lib_text, newline="\n")
    conversion.write_text(conversion_text, newline="\n")
    shutil.copyfile(Path(__file__).with_name("bom_simulcast.rs"), source / "bom_simulcast.rs")
    print("Prepared three-layer simulcast; encoder factories, OpenH264 threading and protobuf unchanged.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("sdk_root", type=Path)
    prepare(parser.parse_args().sdk_root.resolve())
