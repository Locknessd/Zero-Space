#!/usr/bin/env bash
# Run on a Linux x86_64 BUILD host. Does not replace any running renderer's library.
set -euo pipefail
helper_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
build_mode="${BOM_NATIVE_BUILD_MODE:-NVENC}"
[[ "$build_mode" == NVENC || "$build_mode" == SOFTWARE ]] || { echo 'BOM_NATIVE_BUILD_MODE=NVENC or SOFTWARE'; exit 1; }
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-vm-20261121}"
for tool in git python3 cargo "${CC:-clang}" "${CXX:-clang++}" pkg-config cmake protoc; do
  command -v "$tool" >/dev/null || { printf 'Missing build tool: %s\n' "$tool" >&2; exit 1; }
done
[[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]] || { echo 'Requires Linux x86_64.' >&2; exit 1; }
if [[ ! -d "$build_root/.git" ]]; then
  git -c filter.lfs.process= -c filter.lfs.smudge= -c filter.lfs.required=false \
    clone --depth 1 --branch livekit-ffi/v0.13.2 https://github.com/livekit/rust-sdks.git "$build_root"
fi
[[ "$(git -C "$build_root" rev-parse HEAD)" == "7f3ddc08bda60e318d4acdd1625b0723ac6c009f" ]] || exit 1
git -C "$build_root" submodule update --init --recursive
if [[ "$build_mode" == NVENC ]]; then
  export CUDA_HOME="${CUDA_HOME:-/usr/local/cuda}"
  [[ -f "$CUDA_HOME/include/cuda.h" ]] || { echo 'Set CUDA_HOME to a CUDA Toolkit containing include/cuda.h.' >&2; exit 1; }
else
  export CUDA_HOME="$build_root/.bom-software-no-cuda"
  [[ ! -f "$CUDA_HOME/include/cuda.h" ]] || exit 1
fi
export CARGO_TARGET_DIR="${BOM_NATIVE_TARGET_DIR:-$build_root/target/bom-vm-${build_mode,,}-v1}"
python3 "$helper_dir/prepare-native.py" "$build_root"
cd "$build_root"
export CC="${CC:-clang}"
export CXX="${CXX:-clang++}"
cargo test --locked --release -p livekit-ffi bom_simulcast::tests --lib
cargo build --locked --release -p livekit-ffi
plugin="$CARGO_TARGET_DIR/release/liblivekit_ffi.so"
test -f "$plugin"
nm -D "$plugin" | grep ' livekit_bom_simulcast_v1$'
for symbol in livekit_bom_nvenc_v1 livekit_bom_encoder_policy_v1 livekit_bom_nvenc_sessions_v1 livekit_bom_nvenc_failures_v1; do
  nm -D "$plugin" | grep " $symbol$"
done
for symbol in livekit_ffi_initialize livekit_ffi_request livekit_ffi_drop_handle; do
  nm -D "$plugin" | grep " $symbol$"
done
sha256sum "$plugin"
python3 "$helper_dir/verify-simulcast-plugin.py" --plugin "$plugin"
if [[ "$build_mode" == NVENC ]]; then
  python3 "$helper_dir/verify-nvenc-plugin.py" --plugin "$plugin" --compiled-only
else
  python3 "$helper_dir/verify-nvenc-plugin.py" --plugin "$plugin" --compiled-only --allow-unavailable
fi
python3 "$helper_dir/write-native-manifest.py" --source "$build_root" --plugin "$plugin"
echo 'Built library only. Stop renderer and back up the old plugin before installing this matching FFI.'
