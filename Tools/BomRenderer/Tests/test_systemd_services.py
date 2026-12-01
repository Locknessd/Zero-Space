"""Deployment-only unit lifecycle regression tests. Real Linux verification is a separate CI check."""
import contextlib
import io
import os
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'Deployment'))
if os.name == 'nt':
    sys.modules.setdefault('pwd', types.SimpleNamespace())
import deploy_services as services
from deploy_common import DeployError, write_json


class Manager:
    def __init__(self, directory):
        self.directory = directory
        self.loaded = {}
        self.calls = []
        self.denied = False
        self.stop_failure = False
        self.reload_failures = 0

    def run(self, args, **kwargs):
        args = [str(value) for value in args]
        self.calls.append(args)
        if args[:2] == ['systemd-analyze', 'verify']:
            for path in args[2:]:
                text = Path(path).read_text()
                if 'WorkingDirectory="' in text:
                    raise DeployError('invalid WorkingDirectory')
            return 0, ''
        action = args[1]
        if self.denied:
            return 1, 'Access denied'
        if action == 'daemon-reload':
            if self.reload_failures:
                self.reload_failures -= 1
                raise DeployError('daemon-reload failed')
            names = {p.name for p in self.directory.glob('*.service')}
            self.loaded = {name: self.loaded.get(name, self.empty('loaded')) for name in names}
            return 0, ''
        name = args[2]
        if action == 'show':
            state = self.loaded.get(name, self.empty('not-found'))
            return 0, '\n'.join(k+'='+v for k, v in state.items())
        if action == 'stop':
            if self.stop_failure:
                raise DeployError('real stop failure')
            self.loaded[name]['ActiveState'] = 'inactive'
        if action == 'enable':
            self.loaded[name]['UnitFileState'] = 'enabled'
        if action == 'start':
            assert self.loaded[name]['LoadState'] == 'loaded'
            self.loaded[name]['ActiveState'] = 'active'
        return 0, ''

    @staticmethod
    def empty(load):
        return {'LoadState':load, 'ActiveState':'inactive', 'FragmentPath':'',
                'UnitFileState':'disabled' if load == 'loaded' else '', 'NeedDaemonReload':'no'}


class SystemdServicesTests(unittest.TestCase):
    def setUp(self):
        self.temporary = tempfile.TemporaryDirectory()
        self.directory = Path(self.temporary.name)
        self.unit_dir = self.directory/'units'
        self.unit_dir.mkdir()
        self.root = self.directory/'release'
        self.root.mkdir()
        self.shared = self.directory/'shared'
        self.shared.mkdir()
        self.state = {'stablePath':'/workspace/bom-renderer-gpu1',
                      'sharedDir':str(self.shared), 'rendererUser':'root'}
        write_json(self.root/'setup-state.json', self.state)
        self.manager = Manager(self.unit_dir)
        self.stack = contextlib.ExitStack()
        self.addCleanup(self.stack.close)
        self.addCleanup(self.temporary.cleanup)
        self.stack.enter_context(mock.patch.object(services, 'UNIT_DIRECTORY', self.unit_dir))
        self.stack.enter_context(mock.patch.object(services, 'has_systemd', return_value=True))
        self.stack.enter_context(mock.patch.object(services.os, 'geteuid', return_value=0, create=True))
        self.stack.enter_context(mock.patch.object(services, 'find_renderer', return_value=[]))
        self.stack.enter_context(mock.patch.object(services, 'renderer_conflicts', return_value=[]))
        self.stack.enter_context(mock.patch.object(services, 'run', side_effect=self.manager.run))
        self.stack.enter_context(contextlib.redirect_stdout(io.StringIO()))

    def test_fresh_ubuntu_22_and_24_startup_order_and_verified_directives(self):
        for version in ['22.04', '24.04']:
            with self.subTest(ubuntu=version):
                self.manager.calls.clear()
                services.start(self.root, boot=True)
                name = services.unit_name(self.state['stablePath'])
                text = (self.unit_dir/name).read_text()
                self.assertIn('WorkingDirectory=/workspace/bom-renderer-gpu1\n', text)
                self.assertIn('Environment="BOM_RENDERER_SHARED_DIR=', text)
                self.assertIn('ExecStart=/bin/bash "/workspace/', text)
                calls = self.manager.calls
                positions = {action:next(i for i, c in enumerate(calls) if c[1] == action)
                             for action in ['verify', 'daemon-reload', 'enable', 'start']}
                self.assertLess(positions['verify'], positions['daemon-reload'])
                self.assertLess(positions['daemon-reload'], positions['enable'])
                self.assertLess(positions['enable'], positions['start'])
                self.assertEqual(self.manager.loaded[name]['ActiveState'], 'active')

    def test_genuinely_missing_service_is_a_noop(self):
        services.stop_systemd('bom-nonexistent-fixture.service')
        self.assertFalse(any(c[1] == 'stop' for c in self.manager.calls))

    def test_unloaded_file_is_reloaded_before_stopping(self):
        name = 'bom-unloaded-fixture.service'
        (self.unit_dir/name).write_text('[Service]\nExecStart=/bin/true\n')
        services.stop_systemd(name)
        actions = [c[1] for c in self.manager.calls]
        self.assertLess(actions.index('daemon-reload'), actions.index('stop'))

    def test_stopped_running_and_failed_loaded_services_can_be_stopped(self):
        for active in ['inactive', 'active', 'failed']:
            with self.subTest(active=active):
                self.manager.loaded['fixture.service'] = dict(Manager.empty('loaded'), ActiveState=active)
                services.stop_systemd('fixture.service')
                self.assertEqual(self.manager.loaded['fixture.service']['ActiveState'], 'inactive')

    def test_invalid_and_masked_units_are_not_treated_as_missing(self):
        for load in ['bad-setting', 'error', 'masked']:
            self.manager.loaded['fixture.service'] = Manager.empty(load)
            with self.assertRaisesRegex(DeployError, 'LoadState='+load):
                services.stop_systemd('fixture.service')

    def test_permissions_and_real_stop_errors_are_preserved(self):
        self.manager.denied = True
        with self.assertRaisesRegex(DeployError, 'Access denied'):
            services.stop_systemd('fixture.service')
        self.manager.denied = False
        self.manager.loaded['fixture.service'] = Manager.empty('loaded')
        self.manager.stop_failure = True
        with self.assertRaisesRegex(DeployError, 'real stop failure'):
            services.stop_systemd('fixture.service')

    def test_invalid_candidate_never_overwrites_existing_unit(self):
        name = services.unit_name(self.state['stablePath'])
        path = self.unit_dir/name
        path.write_bytes(b'previous valid unit')
        with mock.patch.object(services, 'unit_definitions', return_value={name:'WorkingDirectory="/wrong"'}):
            with self.assertRaisesRegex(DeployError, 'invalid WorkingDirectory'):
                services.configure(self.root)
        self.assertEqual(path.read_bytes(), b'previous valid unit')
        self.assertFalse(any(c[1] == 'daemon-reload' for c in self.manager.calls))

    def test_reload_failure_restores_previous_unit_and_reports_restoration_failure(self):
        name = services.unit_name(self.state['stablePath'])
        path = self.unit_dir/name
        path.write_bytes(b'previous')
        self.manager.reload_failures = 1
        with self.assertRaisesRegex(DeployError, 'daemon-reload failed'):
            services.configure(self.root)
        self.assertEqual(path.read_bytes(), b'previous')
        self.manager.reload_failures = 2
        with self.assertRaisesRegex(DeployError, 'restoration also failed'):
            services.configure(self.root)
        self.assertEqual(path.read_bytes(), b'previous')

    def test_repeated_start_and_independent_gpu1_gpu2(self):
        services.start(self.root, boot=True)
        first = services.unit_name(self.state['stablePath'])
        services.start(self.root, boot=True)
        self.state['stablePath'] = '/workspace/bom-renderer-gpu2'
        write_json(self.root/'setup-state.json', self.state)
        services.start(self.root, boot=True)
        second = services.unit_name(self.state['stablePath'])
        self.assertNotEqual(first, second)
        services.stop_systemd(first)
        self.assertEqual(self.manager.loaded[second]['ActiveState'], 'active')

    def test_directive_specific_escaping(self):
        self.assertEqual(services.working_directory('/workspace/bom'), '/workspace/bom')
        self.assertEqual(services.unit_string('$HOME%value', command=True), '"$$HOME%%value"')
        self.assertEqual(services.unit_string('KEY=$HOME%value'), '"KEY=$HOME%%value"')
        for value in ['"/workspace/bom"', 'relative', '/workspace/a\nb', '/workspace/../etc']:
            with self.assertRaises(DeployError):
                services.working_directory(value)


if __name__ == '__main__':
    unittest.main()
