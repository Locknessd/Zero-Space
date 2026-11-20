#!/usr/bin/env bash
set -euo pipefail
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
exec bash "$renderer_dir/start.sh" "$@"
