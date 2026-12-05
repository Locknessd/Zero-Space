#!/usr/bin/env bash
# Native-only VM deployment. Preserves renderer.env/Unity/identity. Never starts Unity or installs drivers.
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
renderer_dir="${BOM_RENDERER_DIR:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/../../.." && pwd)}"
renderer_dir="$(cd -- "$renderer_dir" && pwd -P)"
tools_dir="${BOM_NATIVE_TOOLS_DIR:-$renderer_dir/Tools/BomRenderer/Native}"
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-simulcast480-v2}"
export BOM_FFI_BUILD_ROOT="$build_root"
export CC="${CC:-clang-21}" CXX="${CXX:-clang++-21}"
plugin="$renderer_dir/BomRenderer_Data/Plugins/liblivekit_ffi.so"
temporary=''
build_temporary=''
abi_temporary=''
backup=''
install_started=0
finish_install() {
  local status=$?
  if (( status != 0 && install_started == 1 )); then
    echo 'Install failed; restoring previous plugin and audit metadata.' >&2
    local restore
    restore="$(mktemp "${plugin}.restore.XXXXXX")"
    if cp -p -- "$backup/liblivekit_ffi.so" "$restore" && mv -f -- "$restore" "$plugin"; then
      for suffix in build.json abi.json; do
        if [[ -f "$backup/liblivekit_ffi.$suffix" ]]; then
          cp -p -- "$backup/liblivekit_ffi.$suffix" "${plugin%.so}.$suffix" || status=1
        else
          rm -f -- "${plugin%.so}.$suffix"
        fi
      done
      echo 'Previous plugin restored. Backup retained.' >&2
    else
      echo "Automatic restore failed; recover the plugin from $backup before running Unity." >&2
      status=1
    fi
  fi
  for file in "$temporary" "$build_temporary" "$abi_temporary"; do
    if [[ -n "$file" && -f "$file" ]]; then rm -f -- "$file"; fi
  done
  exit "$status"
}
trap finish_install EXIT
for file in "$plugin" "$renderer_dir/verify-build-host.py" \
  "$renderer_dir/verify-vm-nvenc.sh" "$tools_dir/build-linux-ffi.sh" "$tools_dir/patch-encoder.py" \
  "$tools_dir/verify-simulcast-plugin.py" "$tools_dir/verify-nvenc-plugin.py" "$tools_dir/bom_nvenc_probe.inc" \
  "$tools_dir/verify-tools-bundle.py" "$tools_dir/build-profile.sh" "$tools_dir/verify-plugin-abi.py"; do
  [[ -f "$file" ]] || { printf 'Missing matching VM deployment file: %s\n' "$file" >&2; exit 1; }
done
for tool in flock readlink git python3 cargo "$CC" "$CXX" cmake pkg-config protoc nm readelf ldd getconf install cmp sha256sum; do
  command -v "$tool" >/dev/null || { printf 'Missing build dependency: %s; see NVENC-VM-DEPLOY.md\n' "$tool" >&2; exit 1; }
done
python3 "$tools_dir/verify-tools-bundle.py" --renderer-root "$renderer_dir"
python3 "$renderer_dir/verify-build-host.py"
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
for file in "${plugin%.so}.build.json" "${plugin%.so}.abi.json"; do
  [[ ! -L "$file" ]] || { echo 'Plugin audit metadata must not be symlinked.' >&2; exit 1; }
done
backup_root="${BOM_NATIVE_BACKUP_ROOT:-$(dirname -- "$renderer_dir")/.bom-native-backups/$(basename -- "$renderer_dir")}"
backup_root="$(readlink -m -- "$backup_root")"
case "$backup_root/" in
  "$renderer_dir/"*) echo 'Native backups must be outside the complete Player directory.' >&2; exit 1 ;;
esac
mkdir -p -- "$backup_root"
chmod 700 -- "$backup_root"
backup="$(mktemp -d "$backup_root/bom-native-before-$(date -u +%Y%m%dT%H%M%SZ).XXXXXX")"
cp -p -- "$plugin" "$backup/liblivekit_ffi.so"
cmp -s -- "$plugin" "$backup/liblivekit_ffi.so"
for suffix in build.json abi.json; do
  if [[ -f "${plugin%.so}.$suffix" ]]; then cp -p -- "${plugin%.so}.$suffix" "$backup/liblivekit_ffi.$suffix"; fi
done
printf 'Previous plugin backed up before build/verification: %s\n' "$backup"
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
export BOM_NATIVE_REQUIRE_NVENC=0
if [[ "$mode" == NVENC_REQUIRED ]]; then export BOM_NATIVE_REQUIRE_NVENC=1; fi
if [[ "$mode" == SOFTWARE ]]; then
  export BOM_NATIVE_BUILD_MODE=SOFTWARE
elif [[ "$mode" == AUTO && ! -f "${CUDA_HOME:-/usr/local/cuda-12.8}/include/cuda.h" ]]; then
  echo 'AUTO: CUDA headers unavailable; explicitly building OpenH264-only fallback.' >&2
  export BOM_NATIVE_BUILD_MODE=SOFTWARE
fi
source "$tools_dir/build-profile.sh"
bom_native_profile "$build_root"
bash "$tools_dir/build-linux-ffi.sh"
built="$BOM_NATIVE_TARGET_DIR/release/liblivekit_ffi.so"
python3 "$tools_dir/verify-simulcast-plugin.py" --plugin "$built"
python3 "$tools_dir/verify-plugin-abi.py" --plugin "$built" --max-glibc "$BOM_NATIVE_HOST_GLIBC"
probe_args=(--plugin "$built" --sessions "$layers")
if [[ "$mode" != NVENC_REQUIRED ]]; then probe_args+=(--allow-unavailable); fi
python3 "$tools_dir/verify-nvenc-plugin.py" "${probe_args[@]}"
if [[ "$mode" == SOFTWARE ]]; then python3 "$tools_dir/verify-software-plugin.py" --plugin "$built"; fi
temporary="$(mktemp "${plugin}.new.XXXXXX")"
install -m 755 "$built" "$temporary"
cmp -s -- "$built" "$temporary"
build_temporary="$(mktemp "${plugin}.build-new.XXXXXX")"
abi_temporary="$(mktemp "${plugin}.abi-new.XXXXXX")"
install -m 600 "${built%.so}.build.json" "$build_temporary"
install -m 600 "${built%.so}.abi.json" "$abi_temporary"
cmp -s -- "${built%.so}.build.json" "$build_temporary"
cmp -s -- "${built%.so}.abi.json" "$abi_temporary"
install_started=1
mv -f -- "$temporary" "$plugin"
temporary=''
mv -f -- "$build_temporary" "${plugin%.so}.build.json"
build_temporary=''
mv -f -- "$abi_temporary" "${plugin%.so}.abi.json"
abi_temporary=''
cmp -s -- "$built" "$plugin"
# Validate again at the installed path: $ORIGIN dependency resolution may differ from the build directory.
python3 "$tools_dir/verify-plugin-abi.py" --plugin "$plugin" --max-glibc "$BOM_NATIVE_HOST_GLIBC"
installed_probe_args=(--plugin "$plugin" --sessions "$layers")
if [[ "$mode" != NVENC_REQUIRED ]]; then installed_probe_args+=(--allow-unavailable); fi
python3 "$tools_dir/verify-nvenc-plugin.py" "${installed_probe_args[@]}"
if [[ "$mode" == SOFTWARE ]]; then python3 "$tools_dir/verify-software-plugin.py" --plugin "$plugin"; fi
install_started=0
printf 'VM native library installed; mode=%s layers=%s. Previous plugin: %s\n' "$mode" "$layers" "$backup"
sha256sum "$plugin"
echo 'Unity was NOT started. Actual published hardware encoding/FPS requires VM/FE runtime evidence.'
echo 'renderer.env and runtime layer/encoder configuration were NOT changed; --mode/--layers control build/probes only.'
