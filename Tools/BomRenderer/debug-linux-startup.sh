#!/usr/bin/env bash
set -euo pipefail
umask 077

build_dir="$(cd -- "${1:-.}" && pwd)"
mode="${2:-inspect}"
if (( $# >= 2 )); then shift 2; else set --; fi
case "$mode" in
  inspect|trace|gdb) ;;
  *) echo "Usage: bash debug-linux-startup.sh BUILD_DIR [inspect|trace|gdb] [Unity arguments]" >&2; exit 2 ;;
esac
cd "$build_dir"
if [[ -f renderer.env ]]; then
  if LC_ALL=C grep -q $'\r' renderer.env; then
    echo "renderer.env contains CRLF. Convert it to LF before sourcing display/credential values." >&2
    exit 2
  fi
  set -a
  source renderer.env
  set +a
fi
export BOM_RENDERER_MODE=1
if [[ "${BOM_RENDERER_DISABLE_IME:-0}" == 1 ]]; then
  export SDL_IM_MODULE=none
  export XMODIFIERS='@im=none'
fi
executable="$build_dir/BomRenderer.x86_64"
if [[ ! -f "$executable" ]]; then executable="$build_dir/LinuxStartupProbe.x86_64"; fi
if [[ ! -f "$executable" ]]; then echo "No renderer/probe executable in $build_dir" >&2; exit 2; fi
output="$build_dir/logs/startup-$(date -u +%Y%m%dT%H%M%SZ)-$$"
mkdir -p "$output"

{
  echo "UTC: $(date -u +%FT%TZ)"
  uname -srm
  printf 'DISPLAY=%q\n' "${DISPLAY-}"
  printf 'XAUTHORITY=%q\n' "${XAUTHORITY-}"
  printf 'LD_PRELOAD=%q\n' "${LD_PRELOAD-}"
  printf 'LD_LIBRARY_PATH=%q\n' "${LD_LIBRARY_PATH-}"
  printf 'XDG_SESSION_TYPE=%q\n' "${XDG_SESSION_TYPE-}"
  printf 'SDL_IM_MODULE=%q\n' "${SDL_IM_MODULE-}"
  printf 'XMODIFIERS=%q\n' "${XMODIFIERS-}"
  printf 'PID 1: '
  cat /proc/1/comm
  if command -v getconf >/dev/null; then getconf GNU_LIBC_VERSION; fi
  if command -v file >/dev/null; then file "$executable" "$build_dir/UnityPlayer.so"; fi
  if command -v sha256sum >/dev/null; then sha256sum "$executable" "$build_dir/UnityPlayer.so"; fi
  if command -v readelf >/dev/null; then readelf -n "$build_dir/UnityPlayer.so"; fi
  if command -v ldd >/dev/null; then
    ldd "$executable" || true
    ldd "$build_dir/UnityPlayer.so" || true
    while IFS= read -r -d '' library; do
      echo "Native dependency check: $library"
      ldd "$library" || true
    done < <(find "$build_dir" -maxdepth 5 -type f -name '*.so*' ! -name 'UnityPlayer.so' -print0)
  fi
  if command -v xdpyinfo >/dev/null; then
    timeout 10 xdpyinfo 2>&1 | head -n 30 || true
  fi
  if command -v xrandr >/dev/null; then timeout 10 xrandr --verbose 2>&1 || true; fi
  if command -v glxinfo >/dev/null; then timeout 15 glxinfo -B 2>&1 || true; fi
  if command -v nvidia-smi >/dev/null; then
    timeout 10 nvidia-smi --query-gpu=name,driver_version --format=csv,noheader 2>&1 || true
  fi
} > "$output/environment.txt" 2>&1

echo "Diagnostic output: $output"
if [[ "$mode" == inspect ]]; then
  cat "$output/environment.txt"
  exit 0
fi
tool=gdb
if [[ "$mode" == trace ]]; then tool=strace; fi
if ! command -v "$tool" >/dev/null; then
  echo "Install $tool inside this container first." >&2
  exit 2
fi
if ! command -v flock >/dev/null; then echo "Install util-linux (flock) first." >&2; exit 2; fi
exec 9> "$build_dir/renderer.lock"
if ! flock -n 9; then echo "Stop the existing renderer before starting a diagnostic run." >&2; exit 2; fi
arguments=(-screen-width 1280 -screen-height 960 -screen-fullscreen 0 -logFile "$output/Player.log" "$@")
status=0
if [[ "$mode" == trace ]]; then
  # Keep every syscall; hide buffer payloads that could contain renderer credentials.
  raw_calls="read,write,readv,writev,pread64,pwrite64,preadv,pwritev,recvfrom,sendto"
  raw_calls+=",recvmsg,sendmsg,recvmmsg,sendmmsg"
  strace -ff -tt -T -s 128 -e "raw=$raw_calls" -o "$output/trace" \
    "$executable" "${arguments[@]}" > "$output/console.log" 2>&1 || status=$?
  grep -n -B 40 -A 12 -E -- '--- SIG(SEGV|ABRT|BUS|ILL|FPE|SYS)|killed by' \
    "$output"/trace.* > "$output/fault-context.txt" || true
  grep -n -B 4 -A 4 -E -- '--- SIG(TERM|INT|HUP|QUIT)|exit_group\(|exited with|killed by' \
    "$output"/trace.* > "$output/termination-context.txt" || true
  tail -n 160 "$output/fault-context.txt"
  echo "Traced program exit status: $status"
else
  gdb -q -batch \
    -ex 'set pagination off' \
    -ex 'set print frame-arguments none' \
    -ex 'handle SIGSEGV stop print nopass' \
    -ex run \
    -ex 'info sharedlibrary' \
    -ex 'info proc mappings' \
    -ex 'info registers' \
    -ex 'x/16i $pc-24' \
    -ex 'thread apply all bt' \
    --args "$executable" "${arguments[@]}" > "$output/gdb.txt" 2>&1 || status=$?
  echo "GDB exit status: $status (this is not the Unity exit status)"
  tail -n 120 "$output/gdb.txt"
fi
echo "Logs saved in: $output"
exit "$status"
