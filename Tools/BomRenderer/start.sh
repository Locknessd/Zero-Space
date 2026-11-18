#!/usr/bin/env bash
# Single entry point; keep environment, audio, IME and instance locking in run-renderer.sh.
set -euo pipefail
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
exec bash "$renderer_dir/run-renderer.sh" "$@"
