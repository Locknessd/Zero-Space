#!/usr/bin/env bash
# Optional synthetic hardware check. Never joins LiveKit or reads/logs credentials.
set -euo pipefail
printf 'NVENC probe: GPU/driver visibility\n'
if ! command -v nvidia-smi >/dev/null 2>&1; then
  echo 'FAIL: nvidia-smi is unavailable inside this container.' >&2
  exit 1
fi
nvidia-smi --query-gpu=name,driver_version --format=csv
printf 'NVIDIA_DRIVER_CAPABILITIES=%s\n' "${NVIDIA_DRIVER_CAPABILITIES:-unset}"
if ! command -v ffmpeg >/dev/null 2>&1; then
  echo 'SKIP: ffmpeg unavailable. Real SDK encoder must be checked through StreamingWebRTC logs.'
  exit 2
fi
ffmpeg -hide_banner -loglevel error -f lavfi -i color=c=black:s=1920x1080:r=60 \
  -frames:v 12 -c:v h264_nvenc -b:v 4500k -an -f null -
echo 'PASS: synthetic 1920x1080 NVENC encode. This does not prove which encoder LiveKit selected.'
