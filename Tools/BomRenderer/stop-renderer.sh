#!/usr/bin/env bash
# Only the executable in this exact deployment directory; never broad pkill or automatic SIGKILL.
set -euo pipefail
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
for proc_exe in /proc/[0-9]*/exe; do
  target="$(readlink -- "$proc_exe" 2>/dev/null)" || continue
  if [[ "$target" != "$renderer_dir/BomRenderer.x86_64" && "$target" != "$renderer_dir/BomRenderer.x86_64 (deleted)" ]]; then
    continue
  fi
  pid="${proc_exe#/proc/}"
  pid="${pid%/exe}"
  printf 'Sending TERM to VM renderer PID %s in this deployment directory.\n' "$pid"
  kill -TERM "$pid"
  for (( attempt=0; attempt<30; attempt++ )); do
    if ! kill -0 "$pid" 2>/dev/null; then break; fi
    sleep 1
  done
  if kill -0 "$pid" 2>/dev/null; then
    echo 'Renderer did not exit within 30s. Inspect logs/supervisor; no forced kill was issued.' >&2
    exit 1
  fi
done
echo 'No matching renderer remains. Stop its VM supervisor first to prevent automatic restart.'
