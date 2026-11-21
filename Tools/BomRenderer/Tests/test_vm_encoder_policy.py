import contextlib
import importlib.util
import io
import json
from pathlib import Path
import tempfile
import unittest
import sys
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "Native"))


def module(path, name):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(value)
    return value


updater = module(TOOLS / "update-renderer-env.py", "vm_updater")
probe = module(TOOLS / "Native/verify-nvenc-plugin.py", "vm_probe")


class Function:
    def __init__(self, value):
        self.value = value

    def __call__(self, *args):
        return self.value(*args) if callable(self.value) else self.value


class VmEncoderChecks(unittest.TestCase):
    def test_mode_changes_preserve_auth_display_audio_and_allow_single_layer(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "renderer.env"
            for mode in ["NVENC_REQUIRED", "AUTO", "SOFTWARE"]:
                path.write_text("BOM_RENDERER_TOKEN=unit-private-value\nDISPLAY=:77\nPULSE_SINK=working\n"
                                "BOM_RENDERER_USE_VIRTUALGL=0\nBOM_RENDERER_VGL_DISPLAY=:99\n")
                with contextlib.redirect_stdout(io.StringIO()):
                    updater.update(path, mode, "0")
                text = path.read_text()
                self.assertIn("LIVEKIT_VIDEO_ENCODER=" + mode, text)
                self.assertIn("LIVEKIT_REQUIRE_HARDWARE=" + ("1" if mode == "NVENC_REQUIRED" else "0"), text)
                for line in ["BOM_RENDERER_TOKEN=unit-private-value", "DISPLAY=:77", "PULSE_SINK=working",
                             "BOM_RENDERER_USE_VIRTUALGL=0", "BOM_RENDERER_VGL_DISPLAY=:99",
                             "LIVEKIT_VIDEO_SIMULCAST=0", "LIVEKIT_GPU_I420=0"]:
                    self.assertIn(line, text)

    def test_invalid_mode_does_not_modify_private_file(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "renderer.env"
            path.write_text("BOM_RENDERER_TOKEN=fixture\n")
            original = path.read_bytes()
            with self.assertRaises(ValueError):
                updater.update(path, "UNSUPPORTED")
            self.assertEqual(path.read_bytes(), original)

    def run_probe(self, flags, sessions, policy=1, allow=False):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "libfixture.so"
            header = bytearray(20)
            header[:5] = b"\x7fELF\x02"
            header[18:20] = (62).to_bytes(2, "little")
            path.write_bytes(header)
            library = type("SyntheticLibrary", (), {})()
            library.livekit_bom_nvenc_v1 = Function(flags)
            library.livekit_bom_encoder_policy_v1 = Function(policy)
            library.livekit_bom_nvenc_sessions_v1 = Function(lambda count: min(count, sessions))
            library.livekit_bom_nvenc_failures_v1 = Function(0)
            args = ["fixture", "--plugin", str(path), "--sessions", "3"]
            if allow:
                args.append("--allow-unavailable")
            output = io.StringIO()
            with mock.patch.object(probe.sys, "platform", "linux"), mock.patch.object(probe.sys, "argv", args), \
                 mock.patch.object(probe.ctypes, "CDLL", return_value=library), \
                 contextlib.redirect_stdout(output), contextlib.redirect_stderr(io.StringIO()):
                status = probe.main()
            result = json.loads(output.getvalue())
            self.assertFalse(result["activeWebRtcEncoderVerified"])
            self.assertFalse(result["resolutionSpecificEncoderInitializationVerified"])
            return status

    def test_three_sessions_are_required_even_if_backend_is_available(self):
        self.assertEqual(self.run_probe(3, 2), 1)
        self.assertEqual(self.run_probe(3, 3), 0)

    def test_unavailable_is_only_allowed_explicitly(self):
        self.assertEqual(self.run_probe(1, 0), 1)
        self.assertEqual(self.run_probe(1, 0, allow=True), 0)

    def test_stale_policy_is_never_accepted_even_with_fallback(self):
        self.assertEqual(self.run_probe(3, 3, policy=0, allow=True), 2)


if __name__ == "__main__":
    unittest.main(verbosity=2)
