#!/usr/bin/env bash
# Separate VM staging only. Never installs drivers/packages or starts Unity.
set -Eeuo pipefail
umask 077
export PATH="${CARGO_HOME:-$HOME/.cargo}/bin:$PATH"
mode=NVENC_REQUIRED
layers=3
while (( $# )); do
  case "$1" in
    --mode) mode="${2:?Pass NVENC_REQUIRED, AUTO or SOFTWARE}"; shift 2 ;;
    --layers) layers="${2:?Pass 1 or 3}"; shift 2 ;;
    *) echo "Unknown setup option: $1" >&2; exit 2 ;;
  esac
done
[[ "$mode" == NVENC_REQUIRED || "$mode" == AUTO || "$mode" == SOFTWARE ]] || exit 2
[[ "$layers" == 1 || "$layers" == 3 ]] || exit 2
renderer_dir="${BOM_RENDERER_DIR:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)}"
renderer_dir="$(cd -- "$renderer_dir" && pwd -P)"
tools_dir="${BOM_NATIVE_TOOLS_DIR:-$renderer_dir/Tools/BomRenderer/Native}"
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-vm-20261121}"
export BOM_FFI_BUILD_ROOT="$build_root"
export CC="${CC:-clang-21}" CXX="${CXX:-clang++-21}"
plugin="$renderer_dir/BomRenderer_Data/Plugins/liblivekit_ffi.so"
temporary=''
trap 'if [[ -n "$temporary" && -f "$temporary" ]]; then rm -f -- "$temporary"; fi' EXIT
for file in "$plugin" "$renderer_dir/renderer.env" "$renderer_dir/update-renderer-env.py" \
  "$renderer_dir/verify-vm-nvenc.sh" "$tools_dir/build-linux-ffi.sh" "$tools_dir/patch-encoder.py" \
  "$tools_dir/verify-simulcast-plugin.py" "$tools_dir/verify-nvenc-plugin.py" "$tools_dir/bom_nvenc_probe.inc"; do
  [[ -f "$file" ]] || { printf 'Missing matching VM deployment file: %s\n' "$file" >&2; exit 1; }
done
for tool in flock readlink git python3 cargo "$CC" "$CXX" cmake pkg-config protoc nm install cmp; do
  command -v "$tool" >/dev/null || { printf 'Missing build dependency: %s; see NVENC-VM-DEPLOY.md\n' "$tool" >&2; exit 1; }
done
[[ ! -L "$plugin" ]] || { echo 'Plugin must be a regular file.' >&2; exit 1; }
exec 9>"$renderer_dir/renderer.lock"
flock -n 9 || { echo 'Stop the VM renderer/supervisor before setup.' >&2; exit 1; }
for proc_exe in /proc/[0-9]*/exe; do
  target="$(readlink -- "$proc_exe" 2>/dev/null)" || continue
  if [[ "$target" == "$renderer_dir/BomRenderer.x86_64" || "$target" == "$renderer_dir/BomRenderer.x86_64 (deleted)" ]]; then
    echo 'VM renderer still running. Stop it before replacing the plugin.' >&2
    exit 1
  fi
done
if [[ "$mode" != SOFTWARE ]]; then
  if bash "$renderer_dir/verify-vm-nvenc.sh"; then
    echo 'FFmpeg VM preflight passed; LiveKit hardware verification is still pending.'
  elif [[ "$mode" == NVENC_REQUIRED ]]; then
    echo 'NVENC_REQUIRED preflight failed; no plugin/config was replaced.' >&2
    exit 1
  else
    echo 'AUTO: FFmpeg preflight failed; hardware unverified, explicit software fallback is permitted.' >&2
  fi
fi
export BOM_NATIVE_BUILD_MODE=NVENC
if [[ "$mode" == SOFTWARE ]]; then
  export BOM_NATIVE_BUILD_MODE=SOFTWARE
elif [[ "$mode" == AUTO && ! -f "${CUDA_HOME:-/usr/local/cuda}/include/cuda.h" ]]; then
  echo 'AUTO: CUDA headers unavailable; explicitly building OpenH264-only fallback.' >&2
  export BOM_NATIVE_BUILD_MODE=SOFTWARE
fi
export BOM_NATIVE_TARGET_DIR="${BOM_NATIVE_TARGET_DIR:-$build_root/target/bom-vm-${BOM_NATIVE_BUILD_MODE,,}-v1}"
bash "$tools_dir/build-linux-ffi.sh"
built="$BOM_NATIVE_TARGET_DIR/release/liblivekit_ffi.so"
python3 "$tools_dir/verify-simulcast-plugin.py" --plugin "$built"
probe_args=(--plugin "$built" --sessions "$layers")
if [[ "$mode" != NVENC_REQUIRED ]]; then probe_args+=(--allow-unavailable); fi
python3 "$tools_dir/verify-nvenc-plugin.py" "${probe_args[@]}"
backup="$(mktemp "${plugin}.before-vm-$(date -u +%Y%m%dT%H%M%SZ).XXXXXX")"
cp -p -- "$plugin" "$backup"
cmp -s -- "$plugin" "$backup"
temporary="$(mktemp "${plugin}.new.XXXXXX")"
install -m 755 "$built" "$temporary"
cmp -s -- "$built" "$temporary"
simulcast=1
if [[ "$layers" == 1 ]]; then simulcast=0; fi
python3 "$renderer_dir/update-renderer-env.py" --path "$renderer_dir/renderer.env" \
  --encoder-mode "$mode" --simulcast "$simulcast"
mv -f -- "$temporary" "$plugin"
temporary=''
install -m 600 "${built%.so}.build.json" "${plugin%.so}.build.json"
printf 'VM native library installed; mode=%s layers=%s. Previous plugin: %s\n' "$mode" "$layers" "$backup"
sha256sum "$plugin"
echo 'Unity was NOT started. Actual published hardware encoding/FPS requires VM/FE runtime evidence.'
