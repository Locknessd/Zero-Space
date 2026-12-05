#!/usr/bin/env bash
# Run only on a private compatible Linux NVIDIA build host/container, not in public VPS bootstrap.
set -euo pipefail
[[ -d /out && -w /out ]] || { echo 'Mount a separate writable /out directory.' >&2; exit 1; }
export BOM_NATIVE_BUILD_MODE="${BOM_NATIVE_BUILD_MODE:-NVENC}"
case "$BOM_NATIVE_BUILD_MODE" in
  NVENC) export BOM_NATIVE_REQUIRE_NVENC=1 ;;
  SOFTWARE) export BOM_NATIVE_REQUIRE_NVENC=0 ;;
  *) echo 'Native artifact mode must be NVENC or SOFTWARE.' >&2; exit 2 ;;
esac
export CUDA_HOME="${CUDA_HOME:-/usr/local/cuda-12.8}"
export CC="${CC:-clang-21}" CXX="${CXX:-clang++-21}"
bash Tools/BomRenderer/Native/build-linux-ffi.sh
glibc="$(getconf GNU_LIBC_VERSION)"
[[ "$glibc" == 'glibc 2.35' ]] || { echo 'Public baseline requires actual glibc2.35 build host.' >&2; exit 1; }
plugin="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-simulcast480-v2}/target/bom-vm-v2/${BOM_NATIVE_BUILD_MODE,,}-glibc2.35/release/liblivekit_ffi.so"
probe_options=()
[[ "${BOM_NATIVE_COMPILE_ONLY:-0}" != 1 ]] || probe_options+=(--compiled-only)
python3 Deployment/record-native-attestation.py --plugin "$plugin" --out /out/native-validation.json \
  --mode "$BOM_NATIVE_BUILD_MODE" "${probe_options[@]}"
install -m 755 "$plugin" /out/liblivekit_ffi.so
install -m 644 "${plugin%.so}.build.json" /out/native-build-provenance.private.json
sha256sum /out/liblivekit_ffi.so
echo 'Preflight attestation only; actual 3-RID NVENC encoding and FE60FPS remain pending.'
