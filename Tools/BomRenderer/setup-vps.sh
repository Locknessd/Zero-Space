#!/usr/bin/env bash
# Install the software simulcast extension. Never installs drivers/packages or starts Unity.
set -Eeuo pipefail
umask 077
export PATH="${CARGO_HOME:-$HOME/.cargo}/bin:$PATH"
renderer_dir="${BOM_RENDERER_DIR:-$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)}"
tools_dir="${BOM_NATIVE_TOOLS_DIR:-$renderer_dir/Tools/BomRenderer/Native}"
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-openh264-20261121}"
export BOM_FFI_BUILD_ROOT="$build_root"
export BOM_SOFTWARE_TARGET_DIR="${BOM_SOFTWARE_TARGET_DIR:-$build_root/target/bom-openh264-v1}"
export CC="${CC:-clang-21}" CXX="${CXX:-clang++-21}"
plugin="$renderer_dir/BomRenderer_Data/Plugins/liblivekit_ffi.so"
temporary=''
trap 'if [[ -n "$temporary" && -f "$temporary" ]]; then rm -f -- "$temporary"; fi' EXIT
for file in "$plugin" "$renderer_dir/renderer.env" "$renderer_dir/update-renderer-env.py" \
  "$tools_dir/build-linux-ffi.sh" "$tools_dir/verify-simulcast-plugin.py"; do
  [[ -f "$file" ]] || { printf 'Missing required file: %s\n' "$file" >&2; exit 1; }
done
for tool in flock readlink git python3 cargo "$CC" "$CXX" cmake pkg-config protoc nm; do
  command -v "$tool" >/dev/null || { printf 'Missing build dependency: %s (see Native/README.md)\n' "$tool" >&2; exit 1; }
done
renderer_dir="$(cd -- "$renderer_dir" && pwd -P)"
exec 9>"$renderer_dir/renderer.lock"
flock -n 9 || { echo 'Stop the renderer/supervisor before setup.' >&2; exit 1; }
for proc_exe in /proc/[0-9]*/exe; do
  target="$(readlink -- "$proc_exe" 2>/dev/null)" || continue
  if [[ "$target" == "$renderer_dir/BomRenderer.x86_64" || "$target" == "$renderer_dir/BomRenderer.x86_64 (deleted)" ]]; then
    echo 'Stop the existing renderer before replacing its plugin.' >&2
    exit 1
  fi
done
bash "$tools_dir/build-linux-ffi.sh"
built="$BOM_SOFTWARE_TARGET_DIR/release/liblivekit_ffi.so"
python3 "$tools_dir/verify-simulcast-plugin.py" --plugin "$built"
backup="$(mktemp "${plugin}.before-openh264-$(date -u +%Y%m%dT%H%M%SZ).XXXXXX")"
cp -p -- "$plugin" "$backup"
cmp -s -- "$plugin" "$backup"
temporary="$(mktemp "${plugin}.new.XXXXXX")"
install -m 755 "$built" "$temporary"
cmp -s -- "$built" "$temporary"
python3 "$renderer_dir/update-renderer-env.py" --path "$renderer_dir/renderer.env"
mv -f -- "$temporary" "$plugin"
temporary=''
printf 'Software simulcast FFI installed. Previous plugin: %s\n' "$backup"
sha256sum "$plugin"
echo 'Setup finished; renderer was not started. Run bash ./run-game.sh and verify outbound RID statistics.'
