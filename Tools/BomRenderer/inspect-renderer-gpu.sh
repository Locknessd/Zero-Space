#!/usr/bin/env bash
set -u
build_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
source "$build_dir/load-renderer-env.sh"
bom_load_renderer_env "${BOM_RENDERER_ENV:-$build_dir/renderer.env}" || exit 1
printf 'UTC: %s\n' "$(date -u +%FT%TZ)"
printf 'NVIDIA_DRIVER_CAPABILITIES=%s\n' "${NVIDIA_DRIVER_CAPABILITIES:-unset}"
printf 'DISPLAY=%s (read-only checks; no mode/GPU selection changes)\n' "${DISPLAY:-unset}"
if command -v xrandr >/dev/null 2>&1; then
  xrandr --current || true
elif command -v xdpyinfo >/dev/null 2>&1; then
  xdpyinfo | grep -E 'dimensions:|vendor string:|version number:' || true
else
  echo 'X11 dimensions/refresh unavailable: install diagnostic utilities separately if needed.'
fi
if command -v nvidia-smi >/dev/null 2>&1; then
  nvidia-smi --query-gpu=name,driver_version,utilization.gpu,memory.used,memory.total --format=csv
  nvidia-smi pmon -s u -c 1 || true
  nvidia-smi --query-gpu=utilization.encoder,utilization.decoder --format=csv || true
else
  echo 'nvidia-smi unavailable; hardware GPU has not been verified.'
fi
if command -v glxinfo >/dev/null 2>&1; then
  if [[ "${BOM_RENDERER_USE_VIRTUALGL:-0}" == 1 ]] && command -v vglrun >/dev/null 2>&1; then
    vglrun -d "${BOM_RENDERER_VGL_DISPLAY:?Set the verified GL/EGL display}" glxinfo -B
  else
    glxinfo -B
  fi
fi
if command -v ldconfig >/dev/null 2>&1; then
  ldconfig -p 2>/dev/null | grep -E 'libnvidia-encode|libGLX_nvidia|libcuda|libnvcuvid' || true
fi
if command -v pactl >/dev/null 2>&1; then
  pactl info || true
  pactl list short sinks || true
fi
if [[ -f "$build_dir/logs/Player.log" ]]; then
  grep -E 'step=(Graphics|Profile|Audio.Published)|\[StreamingPerf\]|\[StreamingWebRTC\]|\[BOM Quality\]' \
    "$build_dir/logs/Player.log" | tail -n 30
fi
echo 'GPU utilization is device/process evidence; FFI submitted FPS alone does not prove encoded or viewer FPS.'
