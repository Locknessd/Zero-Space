import importlib.util
from pathlib import Path
import tempfile
import unittest

NATIVE = Path(__file__).resolve().parents[1] / "Native"
spec = importlib.util.spec_from_file_location("prepare_native", NATIVE / "prepare-native.py")
prepare_native = importlib.util.module_from_spec(spec)
spec.loader.exec_module(prepare_native)


class NativePrepareChecks(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        fixtures = {
            "livekit-ffi/src/lib.rs": "// unrelated upstream code\n",
            "livekit-ffi/src/room_apis/conversion/room.rs":
                "simulcast_layers: default_publish_options.simulcast_layers,\n",
            "webrtc-sys/src/video_encoder_factory.cpp": "// existing factory implementation\n",
            "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp": '{"profile-level-id", "42e01f"}\n',
            "webrtc-sys/build.rs": '    println!("cargo:rerun-if-env-changed=LK_DEBUG_WEBRTC");\n',
        }
        for path, text in fixtures.items():
            target = self.root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(text)

    def tearDown(self):
        self.temp.cleanup()

    def test_idempotent_simulcast_patch_leaves_encoder_and_build_settings_unchanged(self):
        protected = {path: (self.root / path).read_bytes() for path in [
            "webrtc-sys/src/video_encoder_factory.cpp",
            "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp", "webrtc-sys/build.rs"]}
        prepare_native.prepare(self.root)
        first = {path.relative_to(self.root): path.read_bytes() for path in self.root.rglob("*") if path.is_file()}
        prepare_native.prepare(self.root)
        second = {path.relative_to(self.root): path.read_bytes() for path in self.root.rglob("*") if path.is_file()}
        self.assertEqual(first, second)
        self.assertIn(b"existing factory implementation", first[Path("webrtc-sys/src/video_encoder_factory.cpp")])
        for path, original in protected.items():
            self.assertEqual((self.root / path).read_bytes(), original)
        self.assertFalse((self.root / "livekit-ffi/src/bom_encoder.rs").exists())
        self.assertIn(b"854, 480", first[Path("livekit-ffi/src/bom_simulcast.rs")])
        self.assertIn(b"1280, 720", first[Path("livekit-ffi/src/bom_simulcast.rs")])

    def test_unknown_conversion_source_aborts_before_writing_other_files(self):
        path = self.root / "livekit-ffi/src/room_apis/conversion/room.rs"
        path.write_text("changed upstream layout")
        original = (self.root / "livekit-ffi/src/lib.rs").read_bytes()
        with self.assertRaises(ValueError):
            prepare_native.prepare(self.root)
        self.assertEqual((self.root / "livekit-ffi/src/lib.rs").read_bytes(), original)
        self.assertFalse((self.root / "livekit-ffi/src/bom_encoder.rs").exists())


if __name__ == "__main__":
    unittest.main(verbosity=2)
