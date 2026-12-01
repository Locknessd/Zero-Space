import importlib.util
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[3]
TOOLS = ROOT / "Tools/BomRenderer"
BASH = os.environ.get("BOM_TEST_BASH") or shutil.which("bash") or "bash"
spec = importlib.util.spec_from_file_location("updater", TOOLS / "update-renderer-env.py")
updater = importlib.util.module_from_spec(spec)
spec.loader.exec_module(updater)


def posix(path):
    if os.name != "nt":
        return str(path.resolve())
    value = str(path.resolve()).replace("\\", "/")
    return "/" + value[0].lower() + value[2:]


class HostChecks(unittest.TestCase):
    def setUp(self):
        (ROOT / "Temp/BomNvenc60").mkdir(parents=True, exist_ok=True)
        self.temp = tempfile.TemporaryDirectory(prefix="host fixture ", dir=ROOT / "Temp/BomNvenc60")
        self.root = Path(self.temp.name)

    def tearDown(self):
        self.temp.cleanup()

    def test_updater_preserves_private_values_and_working_audio(self):
        env = self.root / "renderer.env"
        original = (
            "BOM_RENDERER_TOKEN=fixture-secret-never-production\r\n"
            "XAUTHORITY=/custom/session.auth\r\nDISPLAY=:77\r\n"
            "PULSE_SERVER=unix:/working/audio/native\r\nPULSE_SINK=working_sink\r\n"
            "LIVEKIT_VIDEO_FPS=30\r\nLIVEKIT_VIDEO_FPS=24\r\n"
            "UNRELATED=value with spaces\r\n"
            "LIVEKIT_VIDEO_SIMULCAST=1\r\n"
        ).encode()
        env.write_bytes(original)
        updater.update(env, "SOFTWARE")
        result = env.read_text()
        for line in ["BOM_RENDERER_TOKEN=fixture-secret-never-production", "XAUTHORITY=/custom/session.auth",
                     "DISPLAY=:77", "PULSE_SERVER=unix:/working/audio/native", "PULSE_SINK=working_sink",
                     "UNRELATED=value with spaces", "LIVEKIT_VIDEO_ENCODER=SOFTWARE", "LIVEKIT_VIDEO_FPS=60"]:
            self.assertIn(line, result)
        self.assertIn("LIVEKIT_VIDEO_SIMULCAST=1", result)
        for line in ["LIVEKIT_VIDEO_WIDTH=1920", "LIVEKIT_VIDEO_HEIGHT=1080",
                     "LIVEKIT_VIDEO_BITRATE_KBPS=6500", "LIVEKIT_REQUIRE_HARDWARE_RENDERING=1",
                     "LIVEKIT_GPU_I420=0", "LIVEKIT_PREFERRED_HW_ENCODER="]:
            self.assertIn(line, result)
        self.assertEqual(result.count("LIVEKIT_VIDEO_FPS="), 1)
        self.assertEqual(next(self.root.glob("*.before-vm-encoder-*")).read_bytes(), original)

    def test_restoration_requests_software_and_removes_old_resolution_and_encoder(self):
        env = self.root / "renderer.env"
        env.write_text("LIVEKIT_VIDEO_WIDTH=2560\nLIVEKIT_VIDEO_HEIGHT=1440\n"
                       "LIVEKIT_VIDEO_BITRATE_KBPS=12000\nLIVEKIT_VIDEO_ENCODER=SOFTWARE\n"
                       "LIVEKIT_REQUIRE_HARDWARE=0\n")
        updater.update(env, "SOFTWARE")
        result = env.read_text()
        for line in ["LIVEKIT_VIDEO_WIDTH=1920", "LIVEKIT_VIDEO_HEIGHT=1080",
                     "LIVEKIT_VIDEO_BITRATE_KBPS=6500", "LIVEKIT_VIDEO_ENCODER=SOFTWARE",
                     "LIVEKIT_REQUIRE_HARDWARE_RENDERING=1",
                     "LIVEKIT_REQUIRE_HARDWARE=0"]:
            self.assertIn(line, result)
        self.assertNotIn("LIVEKIT_VIDEO_WIDTH=2560", result)

    def test_profile_restore_removes_stale_nvenc_requirement(self):
        env = self.root / "renderer.env"
        env.write_text("LIVEKIT_VIDEO_ENCODER=NVENC\nLIVEKIT_REQUIRE_HARDWARE=1\n"
                       "LIVEKIT_REQUIRE_HARDWARE_RENDERING=0\n")
        updater.update(env, "SOFTWARE")
        result = env.read_text()
        for line in ["LIVEKIT_VIDEO_ENCODER=SOFTWARE", "LIVEKIT_REQUIRE_HARDWARE=0",
                     "LIVEKIT_REQUIRE_HARDWARE_RENDERING=1"]:
            self.assertIn(line, result)

    def test_missing_env_does_not_create_credentials(self):
        env = self.root / "renderer.env"
        with self.assertRaises(ValueError):
            updater.update(env, "SOFTWARE")
        self.assertFalse(env.exists())

    def test_loader_is_literal_and_supports_crlf_quotes_spaces(self):
        env = self.root / "renderer.env"
        marker = self.root / "should never execute"
        env.write_bytes(("# fixture\nexport TEST_ONE='value with spaces' # comment\r\n"
                        'TEST_TWO="literal $HOME"\r\nTEST_THREE=$(touch "' + posix(marker) + '")\n'
                        'TEST_FOUR=  60  # inline comment\n').encode())
        command = ('source "$1"; bom_load_renderer_env "$2"; '
                   'printf "%s\\n" "$TEST_ONE" "$TEST_TWO" "$TEST_THREE" "$TEST_FOUR"')
        result = subprocess.run([BASH, "-c", command, "fixture", posix(TOOLS / "load-renderer-env.sh"), posix(env)],
                                text=True, capture_output=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("value with spaces\nliteral $HOME\n$(touch", result.stdout)
        self.assertFalse(marker.exists())
        self.assertTrue(result.stdout.endswith("\n60\n"))

    def test_loader_errors_omit_values(self):
        env = self.root / "renderer.env"
        env.write_text("not an assignment fixture-private-value\n")
        result = subprocess.run([BASH, "-c", 'source "$1"; bom_load_renderer_env "$2"', "fixture",
                                 posix(TOOLS / "load-renderer-env.sh"), posix(env)], text=True, capture_output=True)
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn("fixture-private-value", result.stdout + result.stderr)

    def launch_mode_fixture(self, mode):
        for name in ["start.sh", "run-renderer.sh", "load-renderer-env.sh"]:
            shutil.copyfile(TOOLS / name, self.root / name)
        mocks = self.root / "mocks"
        mocks.mkdir()
        (mocks / "flock").write_text("#!/usr/bin/env bash\nexit 0\n")
        (mocks / "vglrun").write_text('#!/usr/bin/env bash\n[[ "$1" == -d && "$2" == egl0 ]] || exit 8\n'
                                      'shift 2\nexec "$@"\n')
        strict = "1" if mode == "NVENC_REQUIRED" else "0"
        (self.root / "renderer.env").write_text((TOOLS / "renderer.env.example").read_text().replace(
            "BOM_RENDERER_TOKEN=\n", "BOM_RENDERER_TOKEN=fixture-private-value\n").replace(
            "LIVEKIT_VIDEO_ENCODER=NVENC_REQUIRED", "LIVEKIT_VIDEO_ENCODER=" + mode).replace(
            "LIVEKIT_REQUIRE_HARDWARE=1", "LIVEKIT_REQUIRE_HARDWARE=" + ("0" if strict == "1" else "1")))
        player = self.root / "BomRenderer.x86_64"
        player.write_text('#!/usr/bin/env bash\n'
                          '[[ "$LIVEKIT_VIDEO_FPS" == 60 && "$LIVEKIT_VIDEO_CODEC" == H264 && '
                          '"$LIVEKIT_VIDEO_ENCODER" == ' + mode + ' && "$LIVEKIT_VIDEO_BITRATE_KBPS" == 6500 && '
                          '"$LIVEKIT_VIDEO_WIDTH" == 1920 && "$LIVEKIT_VIDEO_HEIGHT" == 1080 && '
                          '"$LIVEKIT_GPU_I420" == 0 && "$LIVEKIT_VIDEO_SIMULCAST" == 1 && '
                          '"$LIVEKIT_REQUIRE_HARDWARE_RENDERING" == 1 && "$LIVEKIT_REQUIRE_HARDWARE" == ' + strict + ' && '
                          '"$LIVEKIT_BOM_NVENC_REQUIRED" == ' + strict + ' && '
                          '"$BOM_RENDERER_QUALITY" == high ]] || exit 7\n'
                          '[[ "$DISPLAY" == :20 && "$PULSE_SINK" == bom_stream && "$SDL_IM_MODULE" == none ]] || exit 9\n'
                          'printf "FIXTURE_PLAYER_OK\\n"\n')
        # Isolate shell argument/IME/secret handling from the separately tested production preflight.
        (mocks / "python3").write_text("#!/usr/bin/env bash\nexit 0\n")
        for file in [player, mocks / "flock", mocks / "vglrun", mocks / "python3"]:
            file.chmod(0o755)
        environment = dict(os.environ)
        environment["BOM_RENDERER_GLOBAL_LOCK"] = posix(self.root / "fixture.lock")
        environment["PATH"] = str(mocks) + os.pathsep + environment["PATH"]
        result = subprocess.run([BASH, posix(self.root / "start.sh")], env=environment,
                                text=True, capture_output=True)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("FIXTURE_PLAYER_OK", result.stdout)
        self.assertNotIn("fixture-private-value", result.stdout + result.stderr)
        for flag in ["-nographics", "-nosound", "-quit"]:
            refused = subprocess.run([BASH, posix(self.root / "start.sh"), flag], env=environment,
                                     text=True, capture_output=True)
            self.assertNotEqual(refused.returncode, 0)
            self.assertNotIn("FIXTURE_PLAYER_OK", refused.stdout)

    def test_software_launcher_preserves_gpu_audio_and_no_secret_logs(self):
        self.launch_mode_fixture("SOFTWARE")

    def test_required_launcher_enforces_native_guard_despite_legacy_config(self):
        self.launch_mode_fixture("NVENC_REQUIRED")

    def test_auto_launcher_clears_strict_guard_despite_legacy_config(self):
        self.launch_mode_fixture("AUTO")


if __name__ == "__main__":
    unittest.main(verbosity=2)
