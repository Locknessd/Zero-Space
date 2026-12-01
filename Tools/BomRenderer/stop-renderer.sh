#!/usr/bin/env bash
# Compatibility entry point: stop the managed supervisor and exact renderer together.
set -euo pipefail
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
exec bash "$renderer_dir/stop-game.sh" "$@"
