#!/usr/bin/env bash
# Run on a Linux x86_64 BUILD host. Does not replace any running renderer's library.
set -euo pipefail
helper_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-build}"
for tool in git python3 cargo "${CC:-clang}" "${CXX:-clang++}" pkg-config cmake protoc; do
  command -v "$tool" >/dev/null || { printf 'Missing build tool: %s\n' "$tool" >&2; exit 1; }
done
[[ "$(uname -m)" == x86_64 ]] || { echo 'Requires Linux x86_64.' >&2; exit 1; }
if [[ ! -d "$build_root/.git" ]]; then
  git clone --depth 1 --branch livekit-ffi/v0.13.2 https://github.com/livekit/rust-sdks.git "$build_root"
fi
[[ "$(git -C "$build_root" rev-parse HEAD)" == \
   "$(git -C "$build_root" rev-parse 'refs/tags/livekit-ffi/v0.13.2^{commit}')" ]] || exit 1
[[ -f "${CUDA_HOME:-/usr/local/cuda}/include/cuda.h" ]] || {
  echo 'Set CUDA_HOME to the CUDA toolkit used to compile NVENC support. See BOM_CONTRACT_UPDATE.md.' >&2
  exit 1
}
export CUDA_HOME="${CUDA_HOME:-/usr/local/cuda}"
python3 "$helper_dir/prepare-native.py" "$build_root"
cd "$build_root"
export CC="${CC:-clang}"
export CXX="${CXX:-clang++}"
cargo test --locked --release -p livekit-ffi bom_simulcast::tests --lib
cargo build --locked --release -p livekit-ffi
test -f target/release/liblivekit_ffi.so
nm -D target/release/liblivekit_ffi.so | grep ' livekit_bom_simulcast_v1$'
sha256sum target/release/liblivekit_ffi.so
echo 'Built library only. Stop renderer and back up the old plugin before installing this matching FFI.'
