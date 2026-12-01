#!/usr/bin/env bash
# Idempotent userspace setup. Never starts Unity, installs a driver or weakens SSH/X11 security.
set -Eeuo pipefail
umask 077
renderer_dir="${BOM_RENDERER_DIR:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)}"
if ! command -v python3 >/dev/null 2>&1; then
  [[ "$(id -u)" == 0 ]] || { echo 'Python 3 setup needs root/passwordless sudo.' >&2; exit 1; }
  source /etc/os-release
  [[ "${ID:-}" == ubuntu && ( "${VERSION_ID:-}" == 22.04 || "${VERSION_ID:-}" == 24.04 ) ]] || exit 1
  apt-get update
  apt-get install -y --no-install-recommends python3
fi
exec python3 "$renderer_dir/Tools/BomRenderer/Deployment/deploy_cli.py" setup --root "$renderer_dir" "$@"
