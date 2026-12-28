"""Host/ABI/pipeline policy tests. Synthetic checks do not establish real VM compatibility."""
import contextlib
import importlib.util
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
NATIVE = TOOLS / "Native"
sys.path.insert(0, str(NATIVE))
BASH = os.environ.get("BOM_TEST_BASH") or shutil.which("bash") or "bash"


def module(path, name):
    spec = importlib.util.spec_from_file_location(name, path)
    value = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(value)
    return value


def posix(path):
    value = str(path.resolve()).replace("\\", "/")
    return "/" + value[0].lower() + value[2:] if os.name == "nt" else value


host = module(TOOLS / "verify-build-host.py", "ubuntu_host")
abi = module(NATIVE / "verify-plugin-abi.py", "ubuntu_abi")
bundle = module(NATIVE / "verify-tools-bundle.py", "ubuntu_bundle")
from bom_native_common import digest, PIPELINE_ID


class UbuntuNativeChecks(unittest.TestCase):
    def test_nvenc_probe_must_use_actual_cuda128_headers_not_a_path_label(self):
        host.validate_cuda_probe("CUDA_HEADER_VERSION=12080\n")
        for output in ["CUDA_HEADER_VERSION=13000", "CUDA_HEADER_VERSION=12060", ""]:
            with self.assertRaises(ValueError):
                host.validate_cuda_probe(output)

    def test_ubuntu2204_and_python310_are_allowed_only_with_real_expected_glibc(self):
        host.validate_os({"ID": "ubuntu", "VERSION_ID": "22.04"}, "2.35", "x86_64", "Linux", (3, 10))
        host.validate_os({"ID": "ubuntu", "VERSION_ID": "24.04"}, "2.39", "x86_64", "Linux", (3, 12))
        for glibc, python in [("2.31", (3, 10)), ("2.39", (3, 10)), ("2.35", (3, 9))]:
            with self.assertRaises(ValueError):
                host.validate_os({"ID": "ubuntu", "VERSION_ID": "22.04"}, glibc, "x86_64", "Linux", python)

    def test_plugin_requires_no_newer_glibc_than_actual_target(self):
        text = "Version needs section '.gnu.version_r':\nName: GLIBC_2.35\nName: GLIBC_2.17\n"
        self.assertEqual(len(abi.evaluate_requirements(text, "2.35")), 2)
        with self.assertRaisesRegex(ValueError, "GLIBC_2.38"):
            abi.evaluate_requirements(text + "Name: GLIBC_2.38\n", "2.35")
        with self.assertRaises(ValueError):
            abi.evaluate_requirements(text, "2.39", "2.34")
        with self.assertRaises(ValueError):
            abi.evaluate_requirements(text + "Name: GLIBC_PRIVATE\n", "2.35")

    def test_missing_and_stale_native_helpers_are_rejected_by_content(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            file = root / "Native/build-linux-ffi.sh"
            file.parent.mkdir()
            file.write_text("new verified NVENC implementation")
            manifest = {"pipelineId": PIPELINE_ID, "files": {"Native/build-linux-ffi.sh": digest(file)}}
            (root / "native-tools.manifest.json").write_text(json.dumps(manifest))
            bundle.verify(root)
            file.write_text("stale software-only implementation")
            with self.assertRaisesRegex(ValueError, "mismatched"):
                bundle.verify(root)
            file.unlink()
            with self.assertRaises(ValueError):
                bundle.verify(root)

    def profile(self, mode, strict="0", header=True, overrides=None):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            cuda = root / "cuda-12.8"
            if header:
                (cuda / "include").mkdir(parents=True)
                (cuda / "include/cuda.h").write_text("synthetic header")
            mocks = root / "mocks"
            mocks.mkdir()
            command = mocks / "getconf"
            command.write_text("#!/usr/bin/env bash\necho 'glibc 2.35'\n")
            command.chmod(0o755)
            environment = dict(os.environ)
            for name in ["BOM_NATIVE_TARGET_DIR", "CARGO_TARGET_DIR"]:
                environment.pop(name, None)
            environment.update(BOM_NATIVE_BUILD_MODE=mode, BOM_NATIVE_REQUIRE_NVENC=strict,
                               CUDA_HOME=posix(cuda), PATH=str(mocks) + os.pathsep + environment["PATH"])
            environment.update(overrides or {})
            code = 'source "$1"; bom_native_profile "$2"; printf "FINAL_CUDA=%s\\n" "$CUDA_HOME"'
            result = subprocess.run([BASH, "-e", "-c", code, "fixture", posix(NATIVE / "build-profile.sh"),
                                     posix(root / "build")], env=environment, text=True, capture_output=True)
            return result, posix(cuda)

    @unittest.skipUnless(sys.platform.startswith("linux"), "Requires native Linux/glibc; Git Bash is not glibc")
    def test_required_nvenc_preserves_real_cuda_and_uses_nvenc_only_cache(self):
        result, cuda = self.profile("NVENC", "1")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("FINAL_CUDA=" + cuda, result.stdout)
        self.assertIn("nvenc-glibc2.35", result.stdout)
        self.assertNotIn("software-no-cuda", result.stdout)

    def test_required_mode_fails_on_missing_cuda_or_software_build(self):
        for mode, header in [("NVENC", False), ("SOFTWARE", True)]:
            result, _ = self.profile(mode, "1", header)
            self.assertNotEqual(result.returncode, 0)
            self.assertNotIn("FINAL_CUDA", result.stdout)

    @unittest.skipUnless(sys.platform.startswith("linux"), "Requires native Linux/glibc; Git Bash is not glibc")
    def test_software_cache_is_separate_and_shared_override_is_rejected(self):
        software, _ = self.profile("SOFTWARE")
        self.assertEqual(software.returncode, 0, software.stderr)
        self.assertIn("software-glibc2.35", software.stdout)
        self.assertIn(".bom-software-no-cuda", software.stdout)
        stale, _ = self.profile("NVENC", "1", overrides={"CARGO_TARGET_DIR": "/old/software"})
        self.assertNotEqual(stale.returncode, 0)
        self.assertIn("Stale/shared target override refused", stale.stderr)

    def test_eager_loader_or_dependency_failure_prevents_abi_acceptance(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "libfixture.so"
            data = bytearray(20)
            data[:6] = b"\x7fELF\x02\x01"
            data[18:20] = (62).to_bytes(2, "little")
            path.write_bytes(data)
            with mock.patch.object(abi.sys, "platform", "linux"), mock.patch.object(abi, "host_glibc", return_value="2.35"):
                with mock.patch.object(abi, "run", side_effect=["", "libmissing.so => not found"]):
                    with self.assertRaisesRegex(ValueError, "unresolved"):
                        abi.verify(path)


if __name__ == "__main__":
    unittest.main(verbosity=2)
