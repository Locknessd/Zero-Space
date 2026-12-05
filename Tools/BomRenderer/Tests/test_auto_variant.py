"""AUTO selection/persistence contracts. No hardware benchmark or VM connection."""
import importlib.util
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
from unittest import mock

TOOLS = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(TOOLS/'Deployment'))
from deploy_common import DeployError, read_env
import deploy_auto


class AutoVariantTests(unittest.TestCase):
    def profile(self, folder):
        root = Path(folder)
        data = json.loads((TOOLS/'stream-profile.json').read_text())
        data.update(runtimeVariant='AUTO', id='fixture-auto')
        (root/'stream-profile.json').write_text(json.dumps(data))
        directory = root/'Deployment'
        directory.mkdir()
        path = directory/'deploy_profile.py'
        path.write_bytes((TOOLS/'Deployment/deploy_profile.py').read_bytes())
        spec = importlib.util.spec_from_file_location('fixture_auto_profile',path)
        profile = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(profile)
        return profile

    def test_absent_nvidia_selects_cpu(self):
        with mock.patch.object(deploy_auto.shutil,'which',return_value=None), \
             mock.patch.object(deploy_auto,'nvidia_device_visible',return_value=False):
            self.assertEqual(deploy_auto.detect()[0],'CPU')

    def test_missing_utility_with_exposed_gpu_fails_closed(self):
        with mock.patch.object(deploy_auto.shutil,'which',return_value=None), \
             mock.patch.object(deploy_auto,'nvidia_device_visible',return_value=True):
            with self.assertRaises(DeployError):
                deploy_auto.detect()

    def test_query_gpu_is_not_locked_to_a_model(self):
        for model in ['RTX 3060','RTX 3080 Ti','RTX 5060 Ti','RTX 5070']:
            with self.subTest(model=model), mock.patch.object(deploy_auto.shutil,'which',return_value='nvidia-smi'), \
                 mock.patch.object(deploy_auto,'nvidia_device_visible',return_value=True), \
                 mock.patch.object(deploy_auto.subprocess,'run',return_value=subprocess.CompletedProcess(
                     [],0,'NVIDIA '+model+', 580.105.08, 0000:01:00.0','')):
                self.assertEqual(deploy_auto.detect()[0],'GPU')

    def test_no_devices_result_is_cpu_not_a_driver_failure(self):
        with mock.patch.object(deploy_auto.shutil,'which',return_value='nvidia-smi'), \
             mock.patch.object(deploy_auto,'nvidia_device_visible',return_value=False), \
             mock.patch.object(deploy_auto.subprocess,'run',return_value=subprocess.CompletedProcess(
                 [],1,'No devices were found','')):
            self.assertEqual(deploy_auto.detect()[0],'CPU')

    def test_driver_failure_or_timeout_does_not_hide_as_cpu(self):
        for outcome in [subprocess.CompletedProcess([],1,'','Driver/library version mismatch'),
                        subprocess.TimeoutExpired('nvidia-smi',15)]:
            with mock.patch.object(deploy_auto.shutil,'which',return_value='nvidia-smi'), \
                 mock.patch.object(deploy_auto,'nvidia_device_visible',return_value=True), \
                 mock.patch.object(deploy_auto.subprocess,'run',side_effect=outcome if isinstance(
                     outcome,Exception) else None,return_value=outcome):
                with self.assertRaises(DeployError):
                    deploy_auto.detect()

    def test_explicit_cpu_is_supported_without_a_gpu_probe(self):
        with mock.patch.object(deploy_auto,'detect',side_effect=AssertionError('No detection for override')):
            self.assertEqual(deploy_auto.select({'BOM_RENDERER_DEVICE':'CPU'}),'CPU')
            with self.assertRaises(DeployError):
                deploy_auto.select({'BOM_RENDERER_DEVICE':'invalid'})

    def test_one_profile_selects_both_backends_and_preserves_runtime_identity(self):
        with tempfile.TemporaryDirectory() as folder:
            profile = self.profile(folder)
            path = Path(folder)/'renderer.env'
            path.write_text('BOM_RENDERER_DEVICE=AUTO\nBOM_RENDERER_ID=gpu1\nBOM_RENDERER_TOKEN=fixture-secret\n'
                            'PULSE_SINK=working\nDISPLAY=:77\nXAUTHORITY=/working/auth\n')
            for selected in ['CPU','GPU','CPU']:
                with mock.patch.object(deploy_auto,'detect',return_value=(selected,'fixture')):
                    profile.configure(path)
                config = read_env(path)
                self.assertEqual(config['BOM_RENDERER_VARIANT'],selected)
                self.assertEqual(config['LIVEKIT_VIDEO_ENCODER'],'SOFTWARE' if selected=='CPU' else 'NVENC_REQUIRED')
                self.assertEqual(config['BOM_RENDERER_ID'],'gpu1')
                self.assertEqual(config['BOM_RENDERER_TOKEN'],'fixture-secret')
                self.assertEqual(config['PULSE_SINK'],'working')
                self.assertEqual(config['XAUTHORITY'],'/working/auth')
                self.assertEqual(config['DISPLAY'],':77')
                self.assertEqual(profile.validate(config),(6500,2500,1000))
                if selected=='GPU':
                    self.assertNotIn('GALLIUM_DRIVER',config)
                    self.assertNotIn('LIBGL_ALWAYS_SOFTWARE',config)
                with mock.patch.object(deploy_auto,'detect',side_effect=AssertionError('No reconnect selection')):
                    profile.activate(config)
                    self.assertEqual(profile.is_cpu(),selected=='CPU')
                wrong = dict(config,LIVEKIT_VIDEO_ENCODER='NVENC_REQUIRED' if selected=='CPU' else 'SOFTWARE')
                with self.assertRaises(DeployError):
                    profile.validate(wrong)
                path.write_text(path.read_text().replace('LIVEKIT_VIDEO_ENCODER='+config['LIVEKIT_VIDEO_ENCODER'],
                    'LIVEKIT_VIDEO_ENCODER='+wrong['LIVEKIT_VIDEO_ENCODER']))
                with mock.patch.object(deploy_auto,'detect',return_value=(selected,'fixture')):
                    profile.configure(path)
                self.assertEqual(read_env(path)['LIVEKIT_VIDEO_ENCODER'],config['LIVEKIT_VIDEO_ENCODER'])

    def test_unconfigured_launch_and_changed_override_require_setup(self):
        with tempfile.TemporaryDirectory() as folder:
            profile = self.profile(folder)
            with self.assertRaises(DeployError):
                profile.is_cpu()
            with self.assertRaises(DeployError):
                profile.activate({})
            with self.assertRaises(DeployError):
                profile.activate({'BOM_RENDERER_VARIANT':'CPU','BOM_RENDERER_DEVICE':'GPU'})
