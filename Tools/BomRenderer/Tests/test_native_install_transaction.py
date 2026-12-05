"""Synthetic installer transaction tests. No real compiler, plugin load, driver or encoder is used."""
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


class NativeInstallTransaction(unittest.TestCase):
    def run_fixture(self, probe_fail=False, metadata_fail=False, abi_fail=False, installed_probe_fail=False):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            native = root / "Tools/BomRenderer/Native"
            native.mkdir(parents=True)
            plugin = root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
            plugin.parent.mkdir(parents=True)
            plugin.write_bytes(b"original-plugin")
            old_manifest = plugin.with_suffix(".build.json")
            old_manifest.write_bytes(b"original-manifest")
            config = root / "renderer.env"
            config.write_bytes(b"BOM_RENDERER_TOKEN=synthetic-private-fixture\nLIVEKIT_VIDEO_ENCODER=SOFTWARE\n")
            player = root / "BomRenderer.x86_64"
            player.write_bytes(b"untouched-player")
            for name in ["setup-vps.sh", "verify-vm-drivers.py"]:
                source = "Native/install-native-plugin.sh" if name == "setup-vps.sh" else name
                shutil.copyfile(TOOLS / source, root / name)
            (root / "verify-build-host.py").write_text("synthetic; mocked")
            (root / "verify-vm-nvenc.sh").write_text("#!/usr/bin/env bash\necho SYNTHETIC_PREFLIGHT\n")
            for name in ["patch-encoder.py", "verify-simulcast-plugin.py", "verify-nvenc-plugin.py",
                         "bom_nvenc_probe.inc", "verify-tools-bundle.py", "verify-plugin-abi.py"]:
                (native / name).write_text("synthetic; mocked")
            shutil.copyfile(TOOLS / "Native/build-profile.sh", native / "build-profile.sh")
            (native / "build-linux-ffi.sh").write_text('''#!/usr/bin/env bash
set -e
[[ "$BOM_NATIVE_BUILD_MODE" == NVENC && "$BOM_NATIVE_REQUIRE_NVENC" == 1 ]] || exit 81
[[ "$CUDA_HOME" == "$BOM_TEST_CUDA" && "$CARGO_TARGET_DIR" == *nvenc-glibc2.35 ]] || exit 82
mkdir -p "$BOM_NATIVE_TARGET_DIR/release"
printf new-plugin > "$BOM_NATIVE_TARGET_DIR/release/liblivekit_ffi.so"
printf new-manifest > "$BOM_NATIVE_TARGET_DIR/release/liblivekit_ffi.build.json"
printf new-abi > "$BOM_NATIVE_TARGET_DIR/release/liblivekit_ffi.abi.json"
''')
            cuda = root / "cuda-12.8"
            (cuda / "include").mkdir(parents=True)
            (cuda / "include/cuda.h").write_text("synthetic CUDA header")
            mocks = root / "mocks"
            mocks.mkdir()
            scripts = {name: "#!/usr/bin/env bash\nexit 0\n" for name in
                       ["git", "cargo", "clang-21", "clang++-21", "cmake", "pkg-config", "protoc", "nm",
                        "readelf", "ldd", "flock", "sha256sum", "chmod"]}
            scripts["getconf"] = "#!/usr/bin/env bash\necho 'glibc 2.35'\n"
            # Git Bash prepends its own /usr/bin on Windows. Keep these synthetic probes first.
            scripts["fixture-path.sh"] = 'export PATH="$BOM_TEST_MOCKS:$PATH"\n'
            scripts["python3"] = '''#!/usr/bin/env bash
if [[ "$1" == *verify-plugin-abi.py && "$BOM_TEST_ABI_FAIL" == 1 ]]; then exit 86; fi
if [[ "$1" == *verify-nvenc-plugin.py ]]; then
  [[ "$*" != *--allow-unavailable* && "$*" == *'--sessions 3'* ]] || exit 83
  [[ "$BOM_TEST_PROBE_FAIL" != 1 ]] || exit 84
  if [[ "$BOM_TEST_INSTALLED_PROBE_FAIL" == 1 ]]; then
    [[ ! -f "$BOM_FFI_BUILD_ROOT/probe-done" ]] || exit 87
    touch "$BOM_FFI_BUILD_ROOT/probe-done"
  fi
fi
exit 0
'''
            scripts["install"] = '#!/usr/bin/env bash\ncp -p -- "$3" "$4"\n'
            real_mv = shutil.which("mv")
            if not real_mv:
                raise RuntimeError("Tests require GNU mv in the shell toolchain PATH.")
            scripts["mv"] = '''#!/usr/bin/env bash
if [[ "$BOM_TEST_METADATA_FAIL" == 1 && "${@: -1}" == *.build.json ]]; then exit 85; fi
exec "$BOM_TEST_REAL_MV" "$@"
'''
            for name, code in scripts.items():
                (mocks / name).write_text(code)
                (mocks / name).chmod(0o755)
            environment = dict(os.environ)
            for name in ["CARGO_TARGET_DIR", "BOM_NATIVE_TARGET_DIR", "BOM_NATIVE_TOOLS_DIR"]:
                environment.pop(name, None)
            backups_path = root.parent / (root.name + "-native-backups")
            environment.update(BOM_NATIVE_BACKUP_ROOT=posix(backups_path),
                               BASH_ENV=posix(mocks / "fixture-path.sh"), BOM_TEST_MOCKS=posix(mocks),
                               BOM_RENDERER_DIR=posix(root), BOM_FFI_BUILD_ROOT=posix(root / "build"),
                               CUDA_HOME=posix(cuda), BOM_TEST_CUDA=posix(cuda), BOM_NATIVE_BUILD_MODE="SOFTWARE",
                               BOM_TEST_PROBE_FAIL="1" if probe_fail else "0",
                               BOM_TEST_ABI_FAIL="1" if abi_fail else "0",
                               BOM_TEST_INSTALLED_PROBE_FAIL="1" if installed_probe_fail else "0",
                               BOM_TEST_METADATA_FAIL="1" if metadata_fail else "0",
                               BOM_TEST_REAL_MV=posix(Path(real_mv)),
                               PATH=str(mocks) + os.pathsep + environment["PATH"])
            result = subprocess.run([BASH, posix(root / "setup-vps.sh"), "--mode", "NVENC_REQUIRED", "--layers", "3"],
                                    env=environment, text=True, capture_output=True)
            self.assertEqual(config.read_bytes(),
                             b"BOM_RENDERER_TOKEN=synthetic-private-fixture\nLIVEKIT_VIDEO_ENCODER=SOFTWARE\n")
            self.assertEqual(player.read_bytes(), b"untouched-player")
            self.assertNotIn("synthetic-private-fixture", result.stdout + result.stderr)
            backups = list(backups_path.glob("bom-native-before-*/liblivekit_ffi.so"))
            self.assertEqual(len(backups), 1, result.stdout + result.stderr)
            self.assertEqual(backups[0].read_bytes(), b"original-plugin")
            self.assertFalse(list(plugin.parent.glob("bom-native-before-*")))
            if probe_fail or metadata_fail or abi_fail or installed_probe_fail:
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(plugin.read_bytes(), b"original-plugin")
                self.assertEqual(old_manifest.read_bytes(), b"original-manifest")
                self.assertFalse(plugin.with_suffix(".abi.json").exists())
            else:
                self.assertEqual(result.returncode, 0, result.stdout + result.stderr)
                self.assertEqual(plugin.read_bytes(), b"new-plugin")
                self.assertEqual(old_manifest.read_bytes(), b"new-manifest")
            shutil.rmtree(backups_path)
            return result.stdout + result.stderr

    def test_success_installs_only_native_and_preserves_env_and_unity(self):
        self.run_fixture()

    def test_nvenc_session_failure_preserves_old_plugin_and_backup(self):
        self.run_fixture(probe_fail=True)

    def test_abi_failure_never_replaces_installed_plugin(self):
        self.run_fixture(abi_fail=True)

    def test_metadata_rename_failure_rolls_back_already_replaced_plugin(self):
        self.assertIn("Previous plugin restored", self.run_fixture(metadata_fail=True))

    def test_installed_path_verification_failure_rolls_back_plugin_and_metadata(self):
        self.assertIn("Previous plugin restored", self.run_fixture(installed_probe_fail=True))


if __name__ == "__main__":
    unittest.main(verbosity=2)
