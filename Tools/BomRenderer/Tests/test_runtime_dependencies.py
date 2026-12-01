"""Public prebuilt FFI validation must not depend on an undeclared compiler/toolchain."""
from pathlib import Path
import sys
import unittest
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/"Deployment"))
import deploy_dependencies as dependencies


class RuntimeDependenciesTests(unittest.TestCase):
    def test_actual_abi_and_nvenc_preflight_tools_are_installed(self):
        self.assertIn("binutils",dependencies.RUNTIME)  # verify-plugin-abi.py calls readelf.
        self.assertIn("ffmpeg",dependencies.RUNTIME)  # Packaged verify-vm-nvenc.sh uses h264_nvenc.
    def test_prebuilt_runtime_does_not_install_a_native_compiler_or_nvidia_driver(self):
        for package in dependencies.RUNTIME:
            self.assertFalse(dependencies.DRIVER_PACKAGE.match(package),package)
            self.assertFalse(dependencies.KERNEL_PACKAGE.match(package),package)
            self.assertNotIn(package,["git","build-essential","cmake","protobuf-compiler","cuda-toolkit-12-8"])
