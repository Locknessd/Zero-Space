"""Isolated Linux/systemd integration: CPU fixtures only; never runs Unity, GPU setup or LiveKit."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import time
import uuid
from unittest import mock

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'Deployment'))
import deploy_services as services
import deploy_release as release
from deploy_common import DeployError, write_json


def command(*args, check=True):
    return subprocess.run(args, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, check=check)


def main(report):
    if sys.platform != 'linux' or os.geteuid() != 0 or not services.has_systemd():
        raise RuntimeError('Actual Linux systemd as PID 1 and root are required; no mocked success allowed.')
    base = Path('/workspace/bom-systemd-fixture-' + uuid.uuid4().hex[:12])
    base.mkdir(parents=True)
    names = set()
    checks = []
    result = {'kind':'isolated CPU fixture, not NVIDIA/Unity/media validation',
              'osRelease':Path('/etc/os-release').read_text(),
              'systemd':command('systemd-analyze', '--version').stdout.splitlines()[0], 'checks':checks}

    def stage(stable, name):
        root = Path(str(stable)+'.releases')/name
        root.mkdir(parents=True)
        shared = Path(str(stable)+'.shared')
        shared.mkdir(exist_ok=True)
        (root/'logs').mkdir()
        state = {'stablePath':str(stable), 'sharedDir':str(shared), 'rendererUser':'root'}
        write_json(root/'setup-state.json', state)
        (root/'renderer.env').write_text('BOM_RENDERER_ID='+stable.name+'\n')
        (root/'run-renderer.sh').write_text('#!/bin/bash\nset -eu\nprintf %s '+name+
            ' > '+str(shared/'started')+'\nexec /bin/sleep 600\n')
        resource = root/'Tools/BomRenderer/Deployment/deploy_boot_resources.py'
        resource.parent.mkdir(parents=True)
        resource.write_text('from pathlib import Path\nPath('+repr(str(shared/'boot'))+').write_text("fixture")\n')
        names.add(services.unit_name(stable))
        return root

    def deploy(root, stable, healthy=True):
        with mock.patch.object(release, 'validate'), mock.patch.object(release, 'setup'), \
                mock.patch.object(release, 'wait_healthy', return_value={'status':'pending-media' if healthy else 'failed'}):
            return release.deploy(root, stable, 'root', boot=True)

    def assert_running(stable, marker):
        unit = services.unit_name(stable)
        command('systemctl', 'is-active', '--quiet', unit)
        assert services.unit_state(unit)['LoadState'] == 'loaded'
        path = Path(str(stable)+'.shared')/'started'
        until = time.monotonic()+5
        while (not path.is_file() or path.read_text() != marker) and time.monotonic() < until:
            time.sleep(.05)
        assert path.read_text() == marker, 'Expected fixture did not execute.'
        assert Path(str(stable)+'.shared', 'boot').is_file(), 'Resources unit did not execute.'
        text = (services.UNIT_DIRECTORY/unit).read_text()
        assert 'WorkingDirectory='+str(stable)+'\n' in text
        command('systemd-analyze', 'verify', str(services.UNIT_DIRECTORY/unit),
                str(services.UNIT_DIRECTORY/unit.replace('.service','-resources.service')))
        return command('systemctl', 'show', unit, '-p', 'MainPID', '--value').stdout.strip()

    try:
        gpu1, gpu2 = base/'gpu1', base/'gpu2'
        a = stage(gpu1, 'v1')
        deploy(a, gpu1)
        pid = assert_running(gpu1, 'v1')
        checks.extend(['fresh install without existing unit', 'actual generated units verify',
                       'automatic enable and start', 'resources service execution'])
        services.start(a, boot=True)
        assert assert_running(gpu1, 'v1') == pid
        checks.append('idempotent start preserves running process')
        a2 = stage(gpu1, 'v1-repeat')
        deploy(a2, gpu1)
        assert_running(gpu1, 'v1-repeat')
        checks.append('repeat deployment of same compiled release fixture')
        b = stage(gpu2, 'v1')
        deploy(b, gpu2)
        pid2 = assert_running(gpu2, 'v1')
        checks.append('independent gpu2 automatic startup')
        next_stage = stage(gpu1, 'v2')
        deploy(next_stage, gpu1)
        pid = assert_running(gpu1, 'v2')
        assert assert_running(gpu2, 'v1') == pid2
        checks.append('upgrade leaves gpu2 running')
        definitions = services.unit_definitions
        def broken(*args):
            units = definitions(*args)
            return {name:text.replace('WorkingDirectory='+str(gpu1),
                    'WorkingDirectory="'+str(gpu1)+'"') for name, text in units.items()}
        invalid = stage(gpu1, 'invalid')
        with mock.patch.object(services, 'unit_definitions', side_effect=broken):
            try:
                deploy(invalid, gpu1)
                raise AssertionError('Actual systemd verifier accepted quoted WorkingDirectory.')
            except DeployError:
                pass
        assert assert_running(gpu1, 'v2') == pid
        checks.append('real parser rejects original quoted-directory regression before stopping old service')
        failure = stage(gpu1, 'rollback')
        try:
            deploy(failure, gpu1, healthy=False)
            raise AssertionError('Synthetic failed health unexpectedly passed.')
        except DeployError:
            pass
        assert gpu1.resolve() == next_stage
        assert_running(gpu1, 'v2')
        checks.append('actual service upgrade rollback restores previous fixture')
        services.stop(next_stage)
        services.stop(next_stage)
        checks.append('running then already stopped service')
        services.stop_systemd('bom-nonexistent-'+uuid.uuid4().hex+'.service')
        checks.append('genuinely nonexistent service stop')
        unit = services.unit_name(gpu1)
        # Simulate a unit file copied onto a fresh host but not daemon-reloaded yet.
        services.stop_systemd(unit)
        assert assert_running(gpu2, 'v1') == pid2
        result['status'] = 'PASS'
    except BaseException as error:
        result.update(status='FAIL', error=str(error))
        raise
    finally:
        for name in names:
            for unit in [name, name.replace('.service','-resources.service')]:
                command('systemctl', 'stop', unit, check=False)
                command('systemctl', 'disable', unit, check=False)
                (services.UNIT_DIRECTORY/unit).unlink(missing_ok=True)
                command('systemctl', 'reset-failed', unit, check=False)
        command('systemctl', 'daemon-reload')
        assert str(base).startswith('/workspace/bom-systemd-fixture-')
        shutil.rmtree(base)
        report.parent.mkdir(parents=True, exist_ok=True)
        report.write_text(json.dumps(result, indent=2)+'\n')
        print(json.dumps(result, indent=2))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--report', type=Path, required=True)
    main(parser.parse_args().report)
