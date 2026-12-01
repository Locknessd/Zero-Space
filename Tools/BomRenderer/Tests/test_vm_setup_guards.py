"""Failure-path install checks with synthetic shell tools; no GPU, library load or private config."""
from pathlib import Path
import os
import shutil
import subprocess
import tempfile
import unittest

TOOLS = Path(__file__).resolve().parents[1]
BASH = os.environ.get("BOM_TEST_BASH") or shutil.which("bash") or "bash"


def posix(path):
    value = str(path.resolve()).replace("\\", "/")
    return "/" + value[0].lower() + value[2:] if os.name == "nt" else value


class VmSetupGuards(unittest.TestCase):
    def run_failure(self, lock_available):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            native = root / "Tools/BomRenderer/Native"
            native.mkdir(parents=True)
            plugin = root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
            plugin.parent.mkdir(parents=True)
            plugin.write_bytes(b"unchanged-original-library")
            config = root / "renderer.env"
            config.write_text("BOM_RENDERER_TOKEN=synthetic-private-fixture\n")
            shutil.copyfile(TOOLS / "Native/install-native-plugin.sh", root / "setup-vps.sh")
            (root / "verify-build-host.py").write_text("not called")
            (root / "verify-vm-nvenc.sh").write_text("#!/usr/bin/env bash\necho PREFLIGHT_FAILED\nexit 1\n")
            for file in ["patch-encoder.py", "verify-simulcast-plugin.py", "verify-nvenc-plugin.py",
                         "bom_nvenc_probe.inc", "verify-tools-bundle.py", "build-profile.sh", "verify-plugin-abi.py"]:
                (native / file).write_text("not called")
            (native / "build-linux-ffi.sh").write_text("#!/usr/bin/env bash\necho WRONG_BUILD_CALLED\nexit 9\n")
            mocks = root / "mocks"
            mocks.mkdir()
            for name in ["git", "cargo", "clang-21", "clang++-21", "cmake", "pkg-config", "protoc",
                         "nm", "python3", "install", "cmp", "readelf", "ldd", "getconf", "sha256sum", "chmod"]:
                file = mocks / name
                file.write_text("#!/usr/bin/env bash\nexit 0\n")
                file.chmod(0o755)
            lock = mocks / "flock"
            lock.write_text("#!/usr/bin/env bash\nexit " + ("0" if lock_available else "1") + "\n")
            lock.chmod(0o755)
            environment = dict(os.environ)
            backups_path = root.parent / (root.name + "-native-backups")
            environment.update(BOM_NATIVE_BACKUP_ROOT=posix(backups_path),
                               BOM_RENDERER_DIR=str(root), BOM_NATIVE_TOOLS_DIR=str(native),
                               PATH=str(mocks) + os.pathsep + environment["PATH"])
            result = subprocess.run([BASH, posix(root / "setup-vps.sh"), "--mode", "NVENC_REQUIRED"],
                                    env=environment, text=True, capture_output=True)
            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(plugin.read_bytes(), b"unchanged-original-library")
            self.assertEqual(config.read_text(), "BOM_RENDERER_TOKEN=synthetic-private-fixture\n")
            self.assertNotIn("WRONG_BUILD_CALLED", result.stdout + result.stderr)
            self.assertNotIn("synthetic-private-fixture", result.stdout + result.stderr)
            if lock_available:
                backups = list(backups_path.glob("bom-native-before-*/liblivekit_ffi.so"))
                self.assertEqual(len(backups), 1, result.stdout + result.stderr)
                self.assertEqual(backups[0].read_bytes(), plugin.read_bytes())
                shutil.rmtree(backups_path)
            return result.stdout + result.stderr

    def test_required_preflight_failure_leaves_plugin_and_private_config_untouched(self):
        self.assertIn("NVENC_REQUIRED preflight failed", self.run_failure(True))

    def test_busy_renderer_lock_stops_setup_before_preflight_or_build(self):
        output = self.run_failure(False)
        self.assertIn("Stop the VM renderer/supervisor", output)
        self.assertNotIn("PREFLIGHT_FAILED", output)


if __name__ == "__main__":
    unittest.main(verbosity=2)
