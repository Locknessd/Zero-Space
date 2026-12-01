#!/usr/bin/env bash
set -euo pipefail
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
exec python3 "$renderer_dir/Tools/BomRenderer/Deployment/deploy_cli.py" restart --root "$renderer_dir" "$@"
