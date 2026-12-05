"""Select once during setup. Missing NVIDIA is different from a broken NVIDIA driver."""
from pathlib import Path
import re
import shutil
import subprocess
from deploy_common import DeployError, emit


def nvidia_device_visible():
    if list(Path('/proc/driver/nvidia/gpus').glob('*')) or list(Path('/dev').glob('nvidia[0-9]*')):
        return True
    for device in Path('/sys/bus/pci/devices').glob('*'):
        try:
            if (device / 'vendor').read_text().strip() == '0x10de' and (
                    device / 'class').read_text().strip().startswith('0x03'):
                return True
        except OSError:
            continue
    return False


def detect():
    binary = shutil.which('nvidia-smi')
    visible = nvidia_device_visible()
    if not binary:
        if visible:
            raise DeployError('NVIDIA device exists but nvidia-smi is missing; repair provider driver. No CPU fallback.')
        return 'CPU', 'No NVIDIA GPU exposed to this host/container.'
    try:
        result = subprocess.run([binary, '--query-gpu=name,driver_version,pci.bus_id', '--format=csv,noheader'],
                                text=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=15)
    except (OSError, subprocess.TimeoutExpired):
        raise DeployError('NVIDIA detection failed/timed out; no automatic CPU fallback for a broken driver.') from None
    if not visible and ((result.returncode == 0 and not result.stdout.strip()) or
                        re.search(r'no devices were found', result.stdout + result.stderr, re.I)):
        return 'CPU', 'nvidia-smi reports no exposed devices.'
    if result.returncode == 0 and result.stdout.strip():
        return 'GPU', 'NVIDIA GPU visible; hardware OpenGL and three NVENC sessions must pass setup.'
    raise DeployError('NVIDIA driver/device query failed; repair passthrough/driver or explicitly select CPU.')


def select(config):
    requested = config.get('BOM_RENDERER_DEVICE', 'AUTO').upper()
    if requested not in {'AUTO', 'GPU', 'CPU'}:
        raise DeployError('BOM_RENDERER_DEVICE must be AUTO, GPU or CPU.')
    selected, reason = detect() if requested == 'AUTO' else (requested, 'Explicit operator selection.')
    emit('Renderer Selection', 'done', 'package=AUTO requested=' + requested + ' selected=' + selected + '; ' + reason)
    return selected
