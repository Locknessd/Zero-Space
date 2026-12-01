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
            "webrtc-sys/src/video_encoder_factory.cpp": (
                "// existing factory implementation\nnamespace livekit_ffi {\n"
                "  bool requested_backend_unavailable = false;\n"
                "  if (requested_backend_unavailable) { }\n}\n"
                "    return encoder_->InitEncode(codec_settings, settings);\n"),
            "livekit-ffi/src/room_apis/server/video_source.rs":
                "                let buffer = colorcvt::to_libwebrtc_buffer(capture.buffer.clone());\n"
                "                source.capture_frame(&frame);\n",
            "livekit/src/room/options.rs": "            width: (width as f64 / scale) as u32,\n",
            "webrtc-sys/src/nvidia/h264_encoder_impl.cpp": (
                'namespace webrtc {\n' + '} catch (const NVENCException& e) {\n' * 2 +
                '  if (result != CUDA_SUCCESS) {\n    return WEBRTC_VIDEO_CODEC_ENCODER_FAILURE;\n  }\n' +
                '  encoder_->CreateDefaultEncoderParams(&nv_initialize_params_, encodeGuid,\n' +
                '  try {\n    encoder_->CreateEncoder(&nv_initialize_params_);\n' +
                '  RTC_LOG(LS_INFO) << "NVIDIA H264 NVENC initialized: "\n'),
            "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp": '{"profile-level-id", "42e01f"}\n',
            "webrtc-sys/build.rs": '    println!("cargo:rerun-if-env-changed=LK_DEBUG_WEBRTC");\n',
        }
        for path, text in fixtures.items():
            target = self.root / path
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text(text)

    def tearDown(self):
        self.temp.cleanup()

    def test_idempotent_simulcast_and_encoder_policy_patch(self):
        protected = {path: (self.root / path).read_bytes() for path in [
            "webrtc-sys/src/video_encoder_factory.cpp",
            "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp", "webrtc-sys/build.rs"]}
        prepare_native.prepare(self.root)
        first = {path.relative_to(self.root): path.read_bytes() for path in self.root.rglob("*") if path.is_file()}
        prepare_native.prepare(self.root)
        second = {path.relative_to(self.root): path.read_bytes() for path in self.root.rglob("*") if path.is_file()}
        self.assertEqual(first, second)
        self.assertIn(b"existing factory implementation", first[Path("webrtc-sys/src/video_encoder_factory.cpp")])
        factory = (self.root / "webrtc-sys/src/video_encoder_factory.cpp").read_text()
        self.assertIn("// BOM strict policy:", factory)
        self.assertIn("// BOM refuse silent CPU fallback", factory)
        self.assertIn("livekit_bom_nvenc_compiled_v1", factory)
        self.assertIn("42e02a", (self.root / "webrtc-sys/src/nvidia/nvidia_encoder_factory.cpp").read_text())
        self.assertTrue((self.root / "livekit-ffi/src/bom_encoder.rs").is_file())
        self.assertTrue((self.root / "livekit-ffi/src/bom_pipeline.rs").is_file())
        self.assertIn("layer.width = 854", factory)
        self.assertTrue((self.root / "webrtc-sys/src/bom_nvenc_probe.inc").is_file())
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

    def test_unknown_native_factory_leaves_all_files_unchanged(self):
        (self.root / "webrtc-sys/src/video_encoder_factory.cpp").write_text("unrecognized factory")
        before = {p: p.read_bytes() for p in self.root.rglob("*") if p.is_file()}
        with self.assertRaises(ValueError):
            prepare_native.prepare(self.root)
        after = {p: p.read_bytes() for p in self.root.rglob("*") if p.is_file()}
        self.assertEqual(before, after)


if __name__ == "__main__":
    unittest.main(verbosity=2)
