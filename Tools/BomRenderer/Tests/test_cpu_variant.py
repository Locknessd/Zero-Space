"""Offline policy tests; not a CPU/NVIDIA VM or frontend benchmark."""
import copy
import importlib.util
import json
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS / "Deployment"))
if os.name == "nt":
    sys.modules.setdefault("pwd", types.SimpleNamespace())
from deploy_common import DeployError, digest, read_env
import deploy_cpu
import deploy_profile
from deploy_layers import layers


class CpuVariantTests(unittest.TestCase):
    def cpu_profile(self, root):
        profile = json.loads((TOOLS / "stream-profile.json").read_text())
        profile.update(runtimeVariant="CPU", encoderPolicy="SOFTWARE", id="fixture-cpu-abi2")
        (root / "stream-profile.json").write_text(json.dumps(profile))
        folder = root / "Deployment"
        folder.mkdir()
        path = folder / "deploy_profile.py"
        path.write_bytes((TOOLS / "Deployment/deploy_profile.py").read_bytes())
        spec = importlib.util.spec_from_file_location("fixture_cpu_profile", path)
        module = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(module)
        return module

    def test_cpu_profile_preserves_private_identity_audio_and_target_layers(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            profile = self.cpu_profile(root)
            path = root / "renderer.env"
            path.write_text("BOM_RENDERER_TOKEN=fixture-secret\nBOM_RENDERER_ID=cpu1\n"
                            "DISPLAY=:77\nXAUTHORITY=/working/auth\nPULSE_SINK=working\n"
                            "LIVEKIT_VIDEO_ENCODER=NVENC_REQUIRED\n")
            profile.configure(path)
            config = read_env(path)
            self.assertEqual(config["BOM_RENDERER_TOKEN"], "fixture-secret")
            self.assertEqual(config["BOM_RENDERER_ID"], "cpu1")
            self.assertEqual(config["PULSE_SINK"], "working")
            self.assertEqual(config["XAUTHORITY"], "/working/auth")
            self.assertEqual(config["DISPLAY"], ":77")
            self.assertEqual(config["LIVEKIT_VIDEO_ENCODER"], "SOFTWARE")
            self.assertEqual(config["LIVEKIT_REQUIRE_HARDWARE_RENDERING"], "0")
            self.assertEqual(config["LIBGL_ALWAYS_SOFTWARE"], "1")
            self.assertEqual(config["LIVEKIT_VIDEO_FPS"], "60")
            self.assertEqual(config["LIVEKIT_VIDEO_LOW_HEIGHT"], "480")
            self.assertEqual(profile.validate(config), (6500, 2500, 1000))
            config["LIVEKIT_VIDEO_ENCODER"] = "NVENC_REQUIRED"
            with self.assertRaises(DeployError):
                profile.validate(config)

    def test_gpu_profile_does_not_accept_cpu_fallback(self):
        with mock.patch.dict(deploy_profile.PROFILE, runtimeVariant="GPU"):
            deploy_profile.activate({})
            config = dict(deploy_profile.FIXED, **deploy_profile.BITRATES)
            config["LIVEKIT_VIDEO_ENCODER"] = "SOFTWARE"
            with self.assertRaises(DeployError):
                deploy_profile.validate(config)

    def test_explicit_cpu_to_gpu_migration_clears_only_cpu_gl_overrides(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "renderer.env"
            path.write_text("BOM_RENDERER_VARIANT=CPU\nBOM_RENDERER_ID=cpu1\n"
                            "BOM_RENDERER_TOKEN=fixture-secret\nPULSE_SINK=working\n"
                            "GALLIUM_DRIVER=llvmpipe\nLIBGL_ALWAYS_SOFTWARE=1\n__GLX_VENDOR_LIBRARY_NAME=mesa\n")
            with mock.patch.dict(deploy_profile.PROFILE, runtimeVariant="GPU"):
                deploy_profile.configure(path)
            config = read_env(path)
            self.assertEqual(config["BOM_RENDERER_VARIANT"], "GPU")
            self.assertEqual(config["BOM_RENDERER_ID"], "cpu1")
            self.assertEqual(config["BOM_RENDERER_TOKEN"], "fixture-secret")
            self.assertEqual(config["PULSE_SINK"], "working")
            for key in ["GALLIUM_DRIVER", "LIBGL_ALWAYS_SOFTWARE", "__GLX_VENDOR_LIBRARY_NAME"]:
                self.assertNotIn(key, config)

    def test_cpu_gl_requires_real_llvmpipe_gl43(self):
        for renderer, version, expected in [("llvmpipe (LLVM 15)", "4.5", True),
                                             ("llvmpipe", "3.3", False),
                                             ("NVIDIA RTX", "4.6", False),
                                             ("softpipe", "4.5", False)]:
            output = "OpenGL renderer string: " + renderer + "\nOpenGL core profile version string: " + version
            self.assertEqual(deploy_cpu.gl_usable(output)[0], expected)
        self.assertFalse(deploy_cpu.gl_usable("llvmpipe without a GL version")[0])

    def test_cpu_three_layers_are_software_and_not_claimed_nvenc(self):
        rows = []
        for rid, width, height in [("a", 1920, 1080), ("b", 1280, 720), ("c", 854, 480)]:
            rows.append({"sid": "fixture", "statsBatch": "1", "sourceEpoch": "1", "rid": rid,
                         "width": str(width), "height": str(height), "encodedInWindow": "120",
                         "sentInWindow": "120", "encodedDeltaValid": "true", "sentDeltaValid": "true",
                         "hardwareEncoding": "false", "encoderName": "OpenH264", "codec": "video/H264",
                         "selectedBackend": "EncoderBackendSoftware"})
        result = layers(rows, software=True)
        self.assertTrue(result["threeLayersVerified"])
        self.assertFalse(result["threeLayersNvencVerified"])
        self.assertFalse(result["stable60FpsVerified"])
        self.assertFalse(layers(rows)["threeLayersVerified"])
        for update in [{"encodedInWindow": "0"}, {"rid": ""}, {"codec": "video/VP8"}]:
            changed = copy.deepcopy(rows)
            changed[0].update(update)
            self.assertFalse(layers(changed, software=True)["threeLayersVerified"])

    def test_native_cpu_probe_does_not_require_or_open_nvenc_sessions(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            plugin = root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
            plugin.parent.mkdir(parents=True)
            plugin.write_bytes(b"fixture")
            with mock.patch.object(deploy_cpu, "run",
                                   return_value=(0, '{"policyAbi":1,"softwareSimulcastAbi":1}')) as run:
                result = deploy_cpu.verify_native(root, {})
            self.assertEqual(result["encoderPolicy"], "SOFTWARE")
            self.assertEqual(result["simulcastAbi"], 2)
            self.assertEqual(result["sha256"], digest(plugin))
            self.assertFalse(result["activeWebRtcEncoderVerified"])
            command = run.call_args_list[-1].args[0]
            self.assertTrue(any(str(p).endswith("verify-software-plugin.py") for p in command))
            self.assertFalse(any("nvenc" in str(p) for p in command))
            self.assertNotIn("--sessions", command)

    def test_native_software_dependencies_do_not_install_cuda(self):
        import deploy_dependencies as deps
        with mock.patch.object(deps, "package_installed", return_value=True), \
                mock.patch.object(deps.shutil, "which", return_value="/fixture/tool"), \
                mock.patch.object(deps, "apt_install") as install, \
                mock.patch.object(deps, "run", return_value=(0, "")):
            deps.native_dependencies(Path("fixture"), "22.04", {}, require_cuda=False)
        self.assertFalse(any("cuda" in str(call.args[0]) for call in install.call_args_list))

    def test_exact480_patch_covers_software_and_is_idempotent(self):
        path = TOOLS / "Native/patch-exact-480.py"
        spec = importlib.util.spec_from_file_location("fixture_cpu_exact480", path)
        patcher = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(patcher)
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            factory = root / "webrtc-sys/src/video_encoder_factory.cpp"
            options = root / "livekit/src/room/options.rs"
            factory.parent.mkdir(parents=True)
            options.parent.mkdir(parents=True)
            factory.write_text("    return encoder_->InitEncode(codec_settings, settings);\n")
            options.write_text("            width: (width as f64 / scale) as u32,\n")
            prepared = patcher.plan(root)
            self.assertNotIn("BomNvencRequired()", prepared[factory])
            self.assertNotIn("LIVEKIT_BOM_NVENC_REQUIRED", prepared[options])
            self.assertIn("livekit_bom_exact_480_software_native_v1", prepared[factory])
            for file, value in prepared.items():
                file.write_text(value)
            self.assertEqual(patcher.plan(root), prepared)
            # A previously patched native source cache must upgrade rather than retaining GPU-only rounding.
            factory.write_text(prepared[factory].replace("if (codec_settings &&", "if (BomNvencRequired() && codec_settings &&"))
            options.write_text(prepared[options].replace("< 0.00001 {", '< 0.00001\n' +
                '                && std::env::var("LIVEKIT_BOM_NVENC_REQUIRED").as_deref() == Ok("1") {'))
            self.assertEqual(patcher.plan(root), prepared)


if __name__ == "__main__":
    unittest.main()
