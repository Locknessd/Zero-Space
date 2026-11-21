#!/usr/bin/env bash
# Shared mode/cache policy. Sourcing does nothing until bom_native_profile is called.
bom_native_profile() {
  local build_root="$1"
  [[ "$build_root" == /* ]] || { echo 'BOM_FFI_BUILD_ROOT must be an absolute path.' >&2; return 1; }
  export BOM_NATIVE_BUILD_MODE="${BOM_NATIVE_BUILD_MODE:-NVENC}"
  case "$BOM_NATIVE_BUILD_MODE" in
    NVENC)
      export CUDA_HOME="${CUDA_HOME:-/usr/local/cuda-12.8}"
      [[ -f "$CUDA_HOME/include/cuda.h" ]] || {
        echo 'NVENC build requires real CUDA_HOME/include/cuda.h; software fallback refused.' >&2
        return 1
      }
      ;;
    SOFTWARE)
      [[ "${BOM_NATIVE_REQUIRE_NVENC:-0}" != 1 ]] || {
        echo 'NVENC_REQUIRED cannot invoke a SOFTWARE native build.' >&2
        return 1
      }
      export CUDA_HOME="$build_root/.bom-software-no-cuda"
      [[ ! -f "$CUDA_HOME/include/cuda.h" ]] || return 1
      ;;
    *) echo 'BOM_NATIVE_BUILD_MODE must be NVENC or SOFTWARE.' >&2; return 1 ;;
  esac
  local glibc expected
  glibc="$(getconf GNU_LIBC_VERSION)" || return 1
  [[ "$glibc" =~ ^glibc\ ([0-9]+\.[0-9]+)$ ]] || {
    echo 'Cannot determine the real host glibc for build-cache isolation.' >&2
    return 1
  }
  export BOM_NATIVE_HOST_GLIBC="${BASH_REMATCH[1]}"
  expected="$build_root/target/bom-vm-v2/${BOM_NATIVE_BUILD_MODE,,}-glibc$BOM_NATIVE_HOST_GLIBC"
  for candidate in "${BOM_NATIVE_TARGET_DIR:-}" "${CARGO_TARGET_DIR:-}"; do
    [[ -z "$candidate" || "$candidate" == "$expected" ]] || {
      echo 'Stale/shared target override refused. Unset BOM_NATIVE_TARGET_DIR and CARGO_TARGET_DIR.' >&2
      return 1
    }
  done
  export BOM_NATIVE_TARGET_DIR="$expected" CARGO_TARGET_DIR="$expected"
  printf '[Native profile] mode=%s CUDA_HOME=%s target=%s glibc=%s\n' \
    "$BOM_NATIVE_BUILD_MODE" "$CUDA_HOME" "$CARGO_TARGET_DIR" "$BOM_NATIVE_HOST_GLIBC"
}
