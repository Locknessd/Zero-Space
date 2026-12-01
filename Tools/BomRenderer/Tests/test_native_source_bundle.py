import importlib.util
import json
from pathlib import Path
import sys
import tarfile
import tempfile
import unittest

NATIVE = Path(__file__).resolve().parents[1] / "Native"
sys.path.insert(0, str(NATIVE))
spec = importlib.util.spec_from_file_location("materializer", NATIVE / "materialize-source.py")
materializer = importlib.util.module_from_spec(spec)
spec.loader.exec_module(materializer)


class NativeSourceTests(unittest.TestCase):
    def test_complete_pinned_source_patches_and_idempotence(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary) / "sdk"
            manifest = materializer.materialize(NATIVE / "Source", root)
            self.assertEqual(manifest["upstreamCommit"], materializer.PINNED_COMMIT)
            self.assertTrue((root / "livekit-protocol/protocol/protobufs/livekit_models.proto").is_file())
            self.assertTrue((root / "yuv-sys/libyuv/source/convert.cc").is_file())
            self.assertTrue((root / "webrtc-sys/src/nvidia/NvCodec/NvCodec/NvEncoder/NvEncoderCuda.cpp").is_file())
            patch_spec = importlib.util.spec_from_file_location("bundle_prepare", NATIVE / "prepare-native.py")
            patch = importlib.util.module_from_spec(patch_spec)
            patch_spec.loader.exec_module(patch)
            patch.prepare(root)
            patch.prepare(root)
            materializer.materialize(NATIVE / "Source", root)
            text = (root / "webrtc-sys/src/video_encoder_factory.cpp").read_text()
            self.assertEqual(text.count("layer.width = 854;"), 1)
            self.assertIn("BomNvencRequired()", text)
            self.assertIn("bom_pipeline::converted", (root / "livekit-ffi/src/room_apis/server/video_source.rs").read_text())
            (root / ".bom-source.json").write_text("{}")
            with self.assertRaises(ValueError):
                materializer.materialize(NATIVE / "Source", root)

    def test_unsafe_archive_entry_is_rejected(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            archive = root / "unsafe.tar.gz"
            with tarfile.open(archive, "w:gz") as output:
                entry = tarfile.TarInfo("../escape")
                output.addfile(entry)
            with self.assertRaises(ValueError):
                materializer.extract(archive, root / "target", 0)


if __name__ == "__main__":
    unittest.main()
