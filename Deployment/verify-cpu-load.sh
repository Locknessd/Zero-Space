#!/usr/bin/env bash
# CI-only clean Ubuntu image: no CUDA/NVIDIA libraries, no Unity or LiveKit connection.
set -euo pipefail
apt-get -o DPkg::Lock::Timeout=120 update
apt-get -o DPkg::Lock::Timeout=120 install -y --no-install-recommends python3 binutils libstdc++6 libasound2 libglib2.0-0
[[ ! -e /usr/local/cuda && ! -e /dev/nvidia0 ]]
python3 /src/Tools/BomRenderer/Native/verify-plugin-abi.py --plugin /out/liblivekit_ffi.so --max-glibc 2.35
python3 /src/Tools/BomRenderer/Native/verify-software-plugin.py --plugin /out/liblivekit_ffi.so
python3 - <<'PY'
import json
from pathlib import Path
p = Path('/out/native-validation.json')
r = json.loads(p.read_text())
assert r['softwareSimulcastAbi'] == 1
r['cpuOnlyHostEagerLoadVerified'] = True
r['cpuOnlyHostSoftwareEncodingVerified'] = False
p.write_text(json.dumps(r, indent=2) + '\n')
PY
