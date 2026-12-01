#!/usr/bin/env bash
# Read-only: no environment sourcing, services, plugin installation or publishing.
set -euo pipefail
umask 077
tools_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
exec python3 "$tools_dir/collect-vfx-performance.py" "$@"
