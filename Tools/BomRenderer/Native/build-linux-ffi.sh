#!/usr/bin/env bash
# Run on a Linux x86_64 BUILD host. Does not replace any running renderer's library.
set -euo pipefail
helper_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
build_root="${BOM_FFI_BUILD_ROOT:-$HOME/bom-livekit-ffi-simulcast480-v2}"
export CC="${CC:-clang-21}" CXX="${CXX:-clang++-21}"
for tool in git python3 cargo "$CC" "$CXX" pkg-config cmake protoc getconf nm readelf ldd; do
  command -v "$tool" >/dev/null || { printf 'Missing build tool: %s\n' "$tool" >&2; exit 1; }
done
[[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]] || { echo 'Requires Linux x86_64.' >&2; exit 1; }
python3 "$helper_dir/verify-tools-bundle.py"
source "$helper_dir/build-profile.sh"
bom_native_profile "$build_root"
python3 "$helper_dir/../verify-build-host.py"
python3 "$helper_dir/materialize-source.py" "$build_root"
python3 "$helper_dir/../verify-build-host.py" --build --mode "$BOM_NATIVE_BUILD_MODE" --source "$build_root"
python3 "$helper_dir/prepare-native.py" "$build_root"
cd "$build_root"
cargo test --locked --release -p livekit-ffi bom_simulcast::tests --lib
cargo test --locked --release -p livekit-ffi bom_pipeline::tests --lib
cargo build --locked --release -p livekit-ffi
plugin="$CARGO_TARGET_DIR/release/liblivekit_ffi.so"
test -f "$plugin"
nm -D "$plugin" | grep ' livekit_bom_simulcast_v2$'
nm -D "$plugin" | grep ' livekit_bom_pipeline_metrics_v1$'
nm -D "$plugin" | grep ' livekit_bom_pipeline_counter_v1$'
nm -D "$plugin" | grep ' livekit_bom_simulcast_480_contract_v1$'
for symbol in livekit_bom_nvenc_v1 livekit_bom_encoder_policy_v1 livekit_bom_nvenc_sessions_v1 livekit_bom_nvenc_failures_v1; do
  nm -D "$plugin" | grep " $symbol$"
done
for symbol in livekit_ffi_initialize livekit_ffi_request livekit_ffi_drop_handle; do
  nm -D "$plugin" | grep " $symbol$"
done
sha256sum "$plugin"
python3 "$helper_dir/verify-plugin-abi.py" --plugin "$plugin" \
  --max-glibc "$BOM_NATIVE_HOST_GLIBC" --report "${plugin%.so}.abi.json"
python3 "$helper_dir/verify-simulcast-plugin.py" --plugin "$plugin"
if [[ "$BOM_NATIVE_BUILD_MODE" == NVENC ]]; then
  python3 "$helper_dir/verify-nvenc-plugin.py" --plugin "$plugin" --compiled-only
else
  python3 "$helper_dir/verify-nvenc-plugin.py" --plugin "$plugin" --compiled-only --allow-unavailable
  python3 "$helper_dir/verify-software-plugin.py" --plugin "$plugin"
fi
python3 "$helper_dir/write-native-manifest.py" --source "$build_root" --plugin "$plugin"
echo 'Built library only. Stop renderer and back up the old plugin before installing this matching FFI.'
