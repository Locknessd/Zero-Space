"""Offline deployment tests: synthetic filesystem/native/service evidence, never a VM success claim."""
import contextlib
import io
import json
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock
from test_simulcast480 import evidence
import zipfile

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "Deployment"))
if os.name == "nt":
    sys.modules.setdefault("pwd", types.SimpleNamespace())
    sys.modules.setdefault("fcntl", types.SimpleNamespace())
import deploy_common as common
import deploy_manifest as manifest
import deploy_native as native
import deploy_release as release
import deploy_dependencies as dependencies
import deploy_health as health
import deploy_setup as setup_module
import deploy_profile as profile


class DeploymentTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        # These legacy fixtures exercise the explicit GPU package. AUTO selection has separate tests;
        # never let the build machine's CPU-only hardware silently select a different fixture mode.
        for patch in [mock.patch.dict(profile.PROFILE, {"runtimeVariant": "GPU"}),
                      mock.patch.dict(profile.FIXED, {}), mock.patch.object(profile, "_selected", "GPU")]:
            patch.start()
            self.addCleanup(patch.stop)
        profile.activate({})

    def tearDown(self):
        self.temp.cleanup()

    def test_literal_configuration_preserved_and_secrets_redacted(self):
        path = self.root / "renderer.env"
        original = "BOM_RENDERER_TOKEN=synthetic-secret-fixture\nDISPLAY=:77\nLITERAL='$(touch forbidden)'\n"
        path.write_text(original)
        common.patch_env(path, {"DISPLAY": ":0", "LIVEKIT_VIDEO_FPS": "60"})
        self.assertEqual(common.read_env(path)["DISPLAY"], ":77")
        self.assertEqual(common.read_env(path)["LITERAL"], "$(touch forbidden)")
        self.assertNotIn("synthetic-secret-fixture", common.redact("server: synthetic-secret-fixture"))
        self.assertFalse((self.root / "forbidden").exists())

    def test_process_control_env_is_rejected_without_printing_value(self):
        for key in ["BASH_ENV", "LD_PRELOAD", "PYTHONPATH"]:
            path = self.root / "renderer.env"
            path.write_text(key + "=private-value\n")
            with self.assertRaises(common.DeployError) as caught:
                common.read_env(path)
            self.assertNotIn("private-value", str(caught.exception))

    def make_manifest(self):
        files = []
        for name in manifest.REQUIRED:
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_bytes(name.encode())
            files.append({"path": name, "sha256": common.digest(path)})
        common.write_json(self.root / "build-manifest.json", {"schema": 1, "buildId": "fixture", "files": files})

    def test_integrity_detects_modified_immutable_script(self):
        self.make_manifest()
        self.assertEqual(manifest.validate(self.root)["buildId"], "fixture")
        (self.root / "run-game.sh").write_text("tampered")
        with self.assertRaises(common.DeployError):
            manifest.validate(self.root)

    def test_runtime_only_accepts_attested_native_hash(self):
        self.make_manifest()
        plugin = self.root / manifest.NATIVE
        plugin.write_bytes(b"verified-native-fixture")
        with self.assertRaises(common.DeployError):
            manifest.validate(self.root, runtime=True)
        common.write_json(self.root / "setup-state.json", {"native": {"sha256": common.digest(plugin)}})
        manifest.validate(self.root, runtime=True)

    def test_recognized_backup_moves_outside_player_unknown_duplicate_blocks(self):
        plugin = self.root / manifest.NATIVE
        plugin.parent.mkdir(parents=True)
        plugin.write_bytes(b"intended")
        backup = plugin.parent / "bom-native-before-fixture/liblivekit_ffi.so"
        backup.parent.mkdir()
        backup.write_bytes(b"backup")
        with contextlib.redirect_stdout(io.StringIO()):
            native.quarantine_old_backups(self.root)
        self.assertFalse(manifest.duplicate_ffi(self.root))
        unknown = plugin.parent / "unknown/liblivekit_ffi.so"
        unknown.parent.mkdir()
        unknown.write_bytes(b"unexpected")
        with self.assertRaises(common.DeployError):
            native.quarantine_old_backups(self.root)
        self.assertTrue(unknown.exists())

    def test_archive_rejects_traversal_and_symlink(self):
        for name, mode in [("../outside", 0), ("symlink", 0o120777)]:
            path = self.root / "test.zip"
            with zipfile.ZipFile(path, "w") as package:
                entry = zipfile.ZipInfo(name)
                entry.external_attr = mode << 16
                package.writestr(entry, b"data")
            with self.assertRaises(common.DeployError):
                manifest.extract(path, self.root / "extract")

    def test_native_reuse_does_not_install_compilers(self):
        prepare = mock.Mock()
        with mock.patch.object(native, "verify", return_value={"policyAbi": 1}), \
             mock.patch.object(native, "run") as run, contextlib.redirect_stdout(io.StringIO()):
            native.ensure(self.root, {}, {}, prepare)
        prepare.assert_not_called()
        run.assert_not_called()

    def test_nvenc_failure_builds_required_mode_and_does_not_fallback(self):
        prepare = mock.Mock()
        with mock.patch.object(native, "verify", side_effect=common.DeployError("session failed")), \
             mock.patch.object(native, "run") as run, contextlib.redirect_stdout(io.StringIO()):
            with self.assertRaises(common.DeployError):
                native.ensure(self.root, {}, {}, prepare)
        prepare.assert_called_once()
        self.assertIn("NVENC_REQUIRED", run.call_args.args[0])
        self.assertNotIn("SOFTWARE", run.call_args.args[0])

    def test_existing_compiled_native_hardware_blocker_does_not_rebuild(self):
        prepare = mock.Mock()
        with mock.patch.object(native, "verify", side_effect=native.NativeCapabilityBlocker("provider blocker")), \
             mock.patch.object(native, "run") as run:
            with self.assertRaises(native.NativeCapabilityBlocker):
                native.ensure(self.root, {}, {}, prepare)
        prepare.assert_not_called()
        run.assert_not_called()

    def test_dependency_plan_never_changes_gpu_driver(self):
        dependencies.reject_driver_plan("Inst cuda-toolkit-12-8 (12.8)")
        for package in ["nvidia-driver-580", "libnvidia-gl-580", "cuda-drivers", "nvidia-dkms-580"]:
            with self.assertRaises(common.DeployError):
                dependencies.reject_driver_plan("Inst " + package + " (580)")
        with self.assertRaises(common.DeployError):
            dependencies.reject_driver_plan("Remv xserver-xorg-video-nvidia-580")

    def test_config_replace_requires_explicit_authorization(self):
        stable = self.root / "stable"
        stage = self.root / "stage"
        stable.mkdir()
        stage.mkdir()
        (stable / "renderer.env").write_text("DISPLAY=:77\n")
        supplied = self.root / "private.env"
        supplied.write_text("DISPLAY=:0\n")
        with self.assertRaises(common.DeployError):
            release.copy_configuration(stable, stage, supplied)
        release.copy_configuration(stable, stage)
        self.assertEqual((stage / "renderer.env").read_text(), "DISPLAY=:77\n")

    def test_unknown_legacy_supervisor_is_never_killed_or_raced(self):
        with mock.patch.object(release, "find_renderer", return_value=[{"pid": 123}]), \
             mock.patch.object(release, "terminate") as terminate:
            with self.assertRaises(common.DeployError):
                release.stop_old(self.root)
        terminate.assert_not_called()

    def test_failed_activation_restores_previous_release_and_restarts_it(self):
        stable = self.root / "bom"
        stable.mkdir()
        (stable / "setup-state.json").write_text("{}")
        releases = Path(str(stable) + ".releases")
        stage = releases / "new"
        stage.mkdir(parents=True)
        with mock.patch.object(release, "validate"), mock.patch.object(release, "setup"), \
             mock.patch.object(release, "configure", return_value={"kind":"detached-supervisor"}), \
             mock.patch.object(release, "stop_old"), mock.patch.object(release, "renderer_conflicts", return_value=[]), \
             mock.patch.object(release, "switch_link") as switch, mock.patch.object(release, "start") as start, \
             mock.patch.object(release, "stop") as stop, \
             mock.patch.object(release, "wait_healthy", return_value={"status": "failed"}), \
             contextlib.redirect_stdout(io.StringIO()):
            with self.assertRaises(common.DeployError):
                release.deploy(stage, stable, "fixture")
        self.assertEqual(switch.call_count, 2)
        self.assertEqual(start.call_count, 2)
        stop.assert_called_once_with(stage)
        restored = switch.call_args.args[1]
        self.assertTrue(restored.is_dir())
        self.assertNotEqual(restored, stage)

    def test_last_disconnect_is_not_connected_from_old_log(self):
        plugin = self.root / manifest.NATIVE
        plugin.parent.mkdir(parents=True)
        plugin.write_bytes(b"fixture")
        rows = [{"tag": "StreamingPerf", "utc": common.utc(), "gpuName": "NVIDIA fixture",
                 "captureFps": "60", "ffiSubmittedFps": "60"}]
        with mock.patch.object(health, "find_renderer", return_value=[]), \
             mock.patch.object(health, "log_rows", return_value=(
                 ["[LiveKitPublisher] Connected", "[LiveKitPublisher] Disconnected"], rows)):
            result = health.status(self.root)
        self.assertFalse(result["liveKitConnected"])
        self.assertFalse(result["hardwareEncodingVerified"])
        self.assertNotEqual(result["status"], "healthy")

    def test_healthy_requires_real_recent_encoded_high_layer_evidence(self):
        plugin = self.root / manifest.NATIVE
        plugin.parent.mkdir(parents=True)
        plugin.write_bytes(b"fixture")
        state = {"native": {"sha256": common.digest(plugin), "policyAbi": 1, "simulcastAbi": 2,
                            "exact480Contract": 1, "pipelineMetricsAbi": 1}}
        common.write_json(self.root / "setup-state.json", state)
        rows = [{"tag": "StreamingPerf", "utc": common.utc(), "gpuName": "NVIDIA fixture",
                 "captureFps": "59", "ffiSubmittedFps": "59"}] + [dict(row, tag="StreamingWebRTC", utc=common.utc())
                                                                            for row in evidence()]
        with mock.patch.object(health, "find_renderer", return_value=[{"pid": 123}]), \
             mock.patch.object(health, "loaded_ffi", return_value=[str(plugin.resolve())]), \
             mock.patch.object(health, "host_status", return_value={"displayVerified": True}), \
             mock.patch.object(health, "log_rows", return_value=(["[LiveKitPublisher] Publishing"], rows)):
            result = health.status(self.root)
            self.assertEqual(result["status"], "healthy")
            self.assertFalse(result["frontendReceptionVerified"])
            self.assertFalse(result["performance60FpsAcceptanceVerified"])
            rows.pop()
            result = health.status(self.root)
            self.assertEqual(result["status"], "pending-media")
            self.assertFalse(result["simulcast"]["threeLayersNvencVerified"])

    def test_failed_setup_is_retryable_and_preserves_private_config(self):
        self.make_manifest()
        path = self.root / "renderer.env"
        path.write_text("BOM_RENDERER_TOKEN=synthetic-private-fixture\nDISPLAY=:77\n"
                        "LIVEKIT_VIDEO_BITRATE_KBPS=4500\n")
        account = types.SimpleNamespace(pw_uid=0, pw_gid=0, pw_name="fixture")
        with mock.patch.object(setup_module.pwd, "getpwnam", return_value=account, create=True), \
             mock.patch.object(setup_module.os, "geteuid", return_value=0, create=True), \
             mock.patch.object(setup_module, "find_renderer", return_value=[]), \
             mock.patch.object(setup_module, "prepare_permissions"), \
             mock.patch.object(setup_module, "gpu_check", return_value={"ubuntu": "22.04"}), \
             mock.patch.object(setup_module, "runtime_dependencies"), \
             mock.patch.object(setup_module, "ensure_display", return_value={}), \
             mock.patch.object(setup_module, "ensure_audio", return_value={}), \
             mock.patch.object(setup_module, "ensure_native", side_effect=common.DeployError("synthetic failure")), \
             contextlib.redirect_stdout(io.StringIO()):
            for _ in range(2):
                with self.assertRaisesRegex(common.DeployError, "synthetic failure"):
                    setup_module.setup(self.root, username="fixture")
                state = common.read_json(self.root / "setup-state.json")
                self.assertTrue(state["setupPending"])
                self.assertEqual(state["native"]["policyAbi"], 0)
                manifest.validate(self.root, runtime=True)
        config = common.read_env(path)
        self.assertEqual(config["BOM_RENDERER_TOKEN"], "synthetic-private-fixture")
        self.assertEqual(config["DISPLAY"], ":77")
        self.assertEqual(config["LIVEKIT_VIDEO_BITRATE_KBPS"], "6500")


if __name__ == "__main__":
    unittest.main(verbosity=2)
