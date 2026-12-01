"""Offline identity/deployment contract checks; no VM failover or production publication."""
import importlib.util
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock

ROOT = Path(__file__).resolve().parents[3]
sys.path.insert(0, str(ROOT / 'Tools/BomRenderer/Deployment'))
sys.path.insert(0, str(ROOT / 'Deployment'))
if os.name == 'nt':
    sys.modules.setdefault('pwd', types.SimpleNamespace())
    sys.modules.setdefault('fcntl', types.SimpleNamespace())
import deploy_common as common
import deploy_download as download
import deploy_process as processes
import deploy_release as release
from private_entry import trusted_command


class StandbyTests(unittest.TestCase):
    def test_id_validation_and_static_commands(self):
        for identity in ['', 'gpu1', 'gpu2', 'X' * 32]:
            self.assertEqual(common.renderer_id({'BOM_RENDERER_ID': identity}), identity)
            command = trusted_command('s0nkate/bom-renderer-deploy', 'a'*40, 'b'*64,
                                      'v2026.11.23.5', 'c'*64, '/workspace/bom-renderer', identity)
            self.assertIn('--renderer-id', command)
            self.assertIn('read -r -s', command)
        for identity in ['x\n', 'a b', 'á', 'x' * 33, '$(id)']:
            with self.assertRaises(common.DeployError):
                common.renderer_id({'BOM_RENDERER_ID': identity})
            with self.assertRaises(ValueError):
                trusted_command('s0nkate/bom-renderer-deploy', 'a'*40, 'b'*64,
                                'v2026.11.23.5', 'c'*64, '/workspace/bom-renderer', identity)

    def test_id_preserved_on_redeployment_and_conflict_rejected(self):
        with tempfile.TemporaryDirectory() as folder:
            stable = Path(folder)/'stable'
            stable.mkdir()
            private = Path(folder)/'renderer.env'
            common.patch_env(private, {'BOM_RENDERER_ID':'gpu1'})
            self.assertEqual(download.configure_renderer_id(private, stable), 'gpu1')
            with self.assertRaises(common.DeployError):
                download.configure_renderer_id(private, stable, 'gpu2')
            self.assertEqual(common.read_env(private)['BOM_RENDERER_ID'], 'gpu1')
            common.patch_env(stable/'renderer.env', {'BOM_RENDERER_ID':'gpu1'})
            stage = Path(folder)/'stage'
            stage.mkdir()
            supplied = Path(folder)/'supplied.env'
            common.patch_env(supplied, {'BOM_RENDERER_TOKEN':'fixture'})
            release.copy_configuration(stable, stage, supplied, True)
            self.assertEqual(common.read_env(stage/'renderer.env')['BOM_RENDERER_ID'], 'gpu1')

    def test_interactive_selection_is_literal(self):
        with tempfile.TemporaryDirectory() as folder:
            private = Path(folder)/'renderer.env'
            with mock.patch.object(sys.stdin, 'isatty', return_value=True), \
                    mock.patch('builtins.input', return_value='gpu2'):
                self.assertEqual(download.configure_renderer_id(private, Path(folder)/'old'), 'gpu2')

    def test_process_restriction_is_per_id_with_legacy_singleton(self):
        candidates = [{'pid':11}, {'pid':12}]
        with mock.patch.object(processes, 'all_renderers', return_value=candidates), \
                mock.patch.object(Path, 'read_bytes', side_effect=[b'BOM_RENDERER_ID=gpu1\0',
                                                                 b'BOM_RENDERER_ID=gpu2\0']):
            self.assertEqual(processes.renderer_conflicts({'BOM_RENDERER_ID':'gpu1'}), [{'pid':11}])
            self.assertEqual(processes.renderer_conflicts({}), candidates)

    def test_installation_lock_remains_even_for_different_ids(self):
        launch = (ROOT/'Tools/BomRenderer/run-renderer.sh').read_text()
        self.assertIn('exec 8>"$renderer_dir/.bom-renderer.lock"', launch)
        self.assertIn('flock -n 8', launch)
        self.assertIn('flock -n 9', launch)
        preflight = (ROOT/'Tools/BomRenderer/Deployment/deploy_preflight.py').read_text()
        self.assertIn('find_renderer(root) or renderer_conflicts(config)', preflight)
        setup = (ROOT/'Tools/BomRenderer/Deployment/deploy_setup.py').read_text()
        self.assertIn('for owned_lock in [lock, root / ".bom-renderer.lock"]', setup)

    def test_no_role_gate_in_capture_or_battle_and_no_same_action_restart(self):
        publisher = (ROOT/'Assets/Scripts/Streaming/LiveKitPublisher.cs').read_text()
        battle = (ROOT/'Assets/Scripts/Core/GameManager.Bom.cs').read_text()
        standby = (ROOT/'Assets/Scripts/Network/WebSocketManager.Standby.cs').read_text()
        self.assertNotIn('IsPrimaryRenderer', publisher)
        self.assertNotIn('publisher.Disconnect()', battle)
        same = battle.split('BomRendererSession.SameAction', 1)[1].split('bool preserveDown', 1)[0]
        self.assertIn('ContinuingSnapshot(snapshot)', same)
        self.assertNotIn('StopBomAction()', same)
        self.assertNotIn('SendBomSignal', same)
        self.assertNotIn('targetFrameRate', standby)
        self.assertIn('SubmittedVideoFrames', standby)
        self.assertIn('meme_battle_renderer_heartbeat', standby)
        self.assertNotIn('"role"', standby)


if __name__ == '__main__':
    unittest.main()
