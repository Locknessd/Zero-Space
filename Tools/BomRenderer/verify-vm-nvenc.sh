#!/usr/bin/env bash
# Never reads renderer.env, joins a room, installs packages/drivers or launches Unity.
set -euo pipefail
helper_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
plugin=''
sessions=3
while (( $# )); do
  case "$1" in
    --plugin) plugin="${2:?Pass the built plugin path}"; shift 2 ;;
    --sessions) sessions="${2:?Pass 1 or 3}"; shift 2 ;;
    *) echo "Unknown preflight option: $1" >&2; exit 2 ;;
  esac
done
[[ "$sessions" == 1 || "$sessions" == 3 ]] || exit 2
[[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]] || { echo 'Requires Linux x86_64 VM.' >&2; exit 1; }
source /etc/os-release
printf '[VM preflight] os=%s architecture=%s utc=%s\n' "$PRETTY_NAME" "$(uname -m)" "$(date -u +%FT%TZ)"
[[ "$ID" == ubuntu && "$VERSION_ID" == 24.04 ]] || {
  echo 'This build workflow targets Ubuntu 24.04. Validate dependencies before using another OS.' >&2
  exit 1
}
for tool in nvidia-smi python3 ffmpeg; do
  command -v "$tool" >/dev/null || { printf 'Missing VM prerequisite: %s\n' "$tool" >&2; exit 1; }
done
nvidia-smi --query-gpu=index,uuid,name,driver_version --format=csv
printf 'CUDA_VISIBLE_DEVICES=%s\n' "${CUDA_VISIBLE_DEVICES:-unset}"
printf 'NVIDIA_DRIVER_CAPABILITIES=%s\n' "${NVIDIA_DRIVER_CAPABILITIES:-unset (normal on a VM)}"
python3 "$helper_dir/verify-vm-drivers.py"
ffmpeg -hide_banner -loglevel error -f lavfi -i testsrc2=size=1920x1080:rate=60 \
  -frames:v 120 -c:v h264_nvenc -f null -
echo '[VM preflight] PASS: FFmpeg encoded 120 H264 NVENC frames (2 seconds of 1080p60 media).'
echo '[VM preflight] This does not prove the LiveKit encoder, three-layer throughput or FE FPS.'
if [[ -n "$plugin" ]]; then
  if [[ -f "$helper_dir/Native/verify-nvenc-plugin.py" ]]; then
    native_dir="$helper_dir/Native"
  else
    native_dir="${BOM_NATIVE_TOOLS_DIR:-$helper_dir/Tools/BomRenderer/Native}"
  fi
  python3 "$native_dir/verify-nvenc-plugin.py" --plugin "$plugin" --sessions "$sessions"
fi
