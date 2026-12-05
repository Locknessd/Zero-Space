#!/usr/bin/env bash
set -euo pipefail
umask 077

renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
cd "$renderer_dir"
config_path="${BOM_RENDERER_ENV:-$renderer_dir/renderer.env}"
source "$renderer_dir/load-renderer-env.sh"
bom_load_renderer_env "$config_path"
variant=GPU
if [[ -f "$renderer_dir/renderer-flavor" ]]; then
  variant="$(tr -d '\r\n' < "$renderer_dir/renderer-flavor")"
fi
case "$variant" in
  AUTO)
    case "${BOM_RENDERER_VARIANT:-}" in
      GPU|CPU) variant="$BOM_RENDERER_VARIANT" ;;
      *) echo 'AUTO package needs setup to select and validate GPU/CPU before launch.' >&2; exit 1 ;;
    esac
    ;;
  GPU) export BOM_RENDERER_VARIANT=GPU ;;
  CPU)
    export BOM_RENDERER_VARIANT=CPU LIBGL_ALWAYS_SOFTWARE=1 GALLIUM_DRIVER=llvmpipe __GLX_VENDOR_LIBRARY_NAME=mesa
    export BOM_RENDERER_USE_VIRTUALGL=0
    ;;
  *) echo 'Unknown package renderer-flavor; refusing launch.' >&2; exit 1 ;;
esac
if [[ "$variant" == CPU ]]; then
  export LIBGL_ALWAYS_SOFTWARE=1 GALLIUM_DRIVER=llvmpipe __GLX_VENDOR_LIBRARY_NAME=mesa
  export BOM_RENDERER_USE_VIRTUALGL=0
fi
export BOM_RENDERER_MODE=1
# This unattended renderer needs no IME. Avoid SDL's Fcitx init dereferencing a missing D-Bus context.
if [[ "${BOM_RENDERER_DISABLE_IME:-1}" == 1 ]]; then
  export SDL_IM_MODULE=none
  export XMODIFIERS='@im=none'
fi
export BOM_SOCKET_URL="${BOM_SOCKET_URL:-https://bom.0space.ai}"
export LIVEKIT_TOKEN_ENDPOINT="${LIVEKIT_TOKEN_ENDPOINT:-https://bom.0space.ai/api/livekit/publisher-token}"
export BOM_RENDERER_QUALITY="${BOM_RENDERER_QUALITY:-high}"
export BOM_ADAPTIVE_RENDER_SCALE="${BOM_ADAPTIVE_RENDER_SCALE:-1}"
export LIVEKIT_VIDEO_WIDTH="${LIVEKIT_VIDEO_WIDTH:-1920}"
export LIVEKIT_VIDEO_HEIGHT="${LIVEKIT_VIDEO_HEIGHT:-1080}"
export LIVEKIT_VIDEO_FPS="${LIVEKIT_VIDEO_FPS:-60}"
export LIVEKIT_VIDEO_BITRATE_KBPS="${LIVEKIT_VIDEO_BITRATE_KBPS:-6500}"
export LIVEKIT_VIDEO_CODEC="${LIVEKIT_VIDEO_CODEC:-H264}"
# VM mode is explicit. Existing SOFTWARE remains a supported diagnostic/fallback mode.
default_encoder=NVENC_REQUIRED
if [[ "$variant" == CPU ]]; then default_encoder=SOFTWARE; fi
export LIVEKIT_VIDEO_ENCODER="${LIVEKIT_VIDEO_ENCODER:-$default_encoder}"
case "$LIVEKIT_VIDEO_ENCODER" in
  NVENC_REQUIRED) export LIVEKIT_REQUIRE_HARDWARE=1 LIVEKIT_BOM_NVENC_REQUIRED=1 ;;
  AUTO|SOFTWARE) export LIVEKIT_REQUIRE_HARDWARE=0 LIVEKIT_BOM_NVENC_REQUIRED=0 ;;
  *) echo 'Set LIVEKIT_VIDEO_ENCODER=NVENC_REQUIRED, AUTO or SOFTWARE.' >&2; exit 1 ;;
esac
if [[ "$variant" == CPU ]]; then
  export LIVEKIT_PREFERRED_HW_ENCODER=''
else
  export LIVEKIT_PREFERRED_HW_ENCODER=nvenc
fi
export LIVEKIT_GPU_I420=0
default_hardware_rendering=1
if [[ "$variant" == CPU ]]; then default_hardware_rendering=0; fi
export LIVEKIT_REQUIRE_HARDWARE_RENDERING="${LIVEKIT_REQUIRE_HARDWARE_RENDERING:-$default_hardware_rendering}"
export BOM_HUD_BOTTOM_INSET="${BOM_HUD_BOTTOM_INSET:-128}"
export LIVEKIT_AUDIO_ENABLED="${LIVEKIT_AUDIO_ENABLED:-1}"
export LIVEKIT_READBACK_RING_SIZE="${LIVEKIT_READBACK_RING_SIZE:-8}"
export LIVEKIT_MAX_FRAME_AGE_MS="${LIVEKIT_MAX_FRAME_AGE_MS:-150}"
export LIVEKIT_MAX_RECONNECT_ATTEMPTS="${LIVEKIT_MAX_RECONNECT_ATTEMPTS:-0}"
export LIVEKIT_MAX_RECONNECT_DELAY_SECONDS="${LIVEKIT_MAX_RECONNECT_DELAY_SECONDS:-15}"
# Explicit 0 remains available for rollback; default publication has all three layers.
export LIVEKIT_VIDEO_SIMULCAST="${LIVEKIT_VIDEO_SIMULCAST:-1}"
export LIVEKIT_VIDEO_LOW_HEIGHT="${LIVEKIT_VIDEO_LOW_HEIGHT:-480}"
export LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS="${LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS:-2500}"
export LIVEKIT_VIDEO_LOW_BITRATE_KBPS="${LIVEKIT_VIDEO_LOW_BITRATE_KBPS:-1000}"
if [[ -z "${BOM_RENDERER_TOKEN:-}" ]]; then unset BOM_RENDERER_TOKEN; fi
if [[ -z "${RENDERER_TOKEN:-}" ]]; then unset RENDERER_TOKEN; fi
if [[ -z "${BOM_RENDERER_TOKEN:-${RENDERER_TOKEN:-}}" && ! -f "$renderer_dir/BomRenderer.local.json" ]]; then
  echo "Missing renderer credential. Set BOM_RENDERER_TOKEN in renderer.env or use a local JSON config." >&2
  exit 1
fi
if [[ -z "${DISPLAY:-}" ]]; then
  echo "Missing DISPLAY. Start a GPU-backed X11 display and configure DISPLAY/XAUTHORITY for this user." >&2
  exit 1
fi
if [[ ! -x "$renderer_dir/BomRenderer.x86_64" ]]; then
  echo "Missing executable BomRenderer.x86_64. Upload the complete Linux player build and chmod +x it." >&2
  exit 1
fi
for argument in "$@"; do
  if [[ "$argument" == "-nographics" || "$argument" == "-nosound" || "$argument" == "-quit" ]]; then
    echo "This renderer requires graphics, game audio and a persistent player; refused incompatible flag." >&2
    exit 1
  fi
done
if ! command -v flock >/dev/null 2>&1; then
  echo "Install util-linux (flock) to enforce a single renderer instance." >&2
  exit 1
fi
exec 8>"$renderer_dir/.bom-renderer.lock"
if ! flock -n 8; then
  echo "Another process already owns this renderer installation." >&2
  exit 1
fi
python3 "$renderer_dir/Tools/BomRenderer/Deployment/deploy_cli.py" preflight --root "$renderer_dir"
if [[ -n "${BOM_RENDERER_ID:-}" ]]; then
  [[ "$BOM_RENDERER_ID" =~ ^[A-Za-z0-9_-]{1,32}$ ]] || { echo "Invalid BOM_RENDERER_ID." >&2; exit 1; }
  export BOM_RENDERER_GLOBAL_LOCK="/run/lock/bom-arena-renderer-${BOM_RENDERER_ID}.lock"
fi
exec 9>"${BOM_RENDERER_GLOBAL_LOCK:-/run/lock/bom-arena-renderer.lock}"
if ! flock -n 9; then
  echo "Another renderer already owns the publisher lock." >&2
  exit 1
fi
mkdir -p "$renderer_dir/logs"
printf '[BOM launch] selectedDevice=%s target=%sx%s fps=%s bitrateKbps=%s codec=%s requestedEncoder=%s; not verified yet\n' \
  "$variant" "$LIVEKIT_VIDEO_WIDTH" "$LIVEKIT_VIDEO_HEIGHT" "$LIVEKIT_VIDEO_FPS" "$LIVEKIT_VIDEO_BITRATE_KBPS" \
  "$LIVEKIT_VIDEO_CODEC" "$LIVEKIT_VIDEO_ENCODER"
player=("$renderer_dir/BomRenderer.x86_64" -force-glcore
  -screen-width "$LIVEKIT_VIDEO_WIDTH"
  -screen-height "$LIVEKIT_VIDEO_HEIGHT" -screen-fullscreen 0
  -logFile "$renderer_dir/logs/Player.log")
if [[ "${BOM_RENDERER_USE_VIRTUALGL:-0}" == 1 ]]; then
  if ! command -v vglrun >/dev/null 2>&1 || [[ -z "${BOM_RENDERER_VGL_DISPLAY:-}" ]]; then
    echo "Configure vglrun and BOM_RENDERER_VGL_DISPLAY after validating the actual NVIDIA GL/EGL display." >&2
    exit 1
  fi
  exec vglrun -d "$BOM_RENDERER_VGL_DISPLAY" "${player[@]}" "$@" 2>>"$renderer_dir/logs/Native.log"
fi
exec "${player[@]}" "$@" 2>>"$renderer_dir/logs/Native.log"
