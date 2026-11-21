#!/usr/bin/env bash
# Read-only collection. No arguments/environment dumps, tokens or room connections.
set -u
umask 077
if [[ "${1:-}" == --seconds ]]; then
  seconds="${2:-}"
elif (( $# <= 1 )); then
  seconds="${1:-60}"
else
  echo 'Usage: capture-vm-metrics.sh [--seconds] 5..600' >&2
  exit 2
fi
[[ "$seconds" =~ ^[0-9]+$ ]] && (( seconds >= 5 && seconds <= 600 )) || exit 2
renderer_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd -P)"
folder="$renderer_dir/logs/vm-metrics-$(date -u +%Y%m%dT%H%M%SZ)-$$"
mkdir -p "$folder"
printf 'UTC=%s seconds=%s\n' "$(date -u +%FT%TZ)" "$seconds" > "$folder/time.txt"
for file in cpu.max cpu.stat cpuset.cpus.effective; do
  if [[ -r "/sys/fs/cgroup/$file" ]]; then cp "/sys/fs/cgroup/$file" "$folder/$file.before"; fi
done
pid=''
for proc_exe in /proc/[0-9]*/exe; do
  target="$(readlink -- "$proc_exe" 2>/dev/null)" || continue
  if [[ "$target" == "$renderer_dir/BomRenderer.x86_64" ]]; then
    pid="${proc_exe#/proc/}"
    pid="${pid%/exe}"
    break
  fi
done
if [[ -n "$pid" ]] && command -v pidstat >/dev/null; then
  pidstat -t -p "$pid" 1 "$seconds" > "$folder/cpu-threads.txt" 2>&1 &
  cpu_job=$!
else
  echo 'pidstat or matching renderer unavailable; per-thread CPU not measured.' > "$folder/cpu-threads.txt"
  cpu_job=''
fi
# Record the actual renderer cgroup and its ancestors; a VM's root quota alone is insufficient.
cgroup_path=/sys/fs/cgroup
if [[ -n "$pid" && -r "/proc/$pid/cgroup" ]]; then
  while IFS=: read -r hierarchy controllers relative; do
    if [[ "$hierarchy" == 0 && -z "$controllers" ]]; then
      resolved="$(readlink -f -- "/sys/fs/cgroup$relative" 2>/dev/null)" || continue
      if [[ "$resolved" == /sys/fs/cgroup || "$resolved" == /sys/fs/cgroup/* ]]; then cgroup_path="$resolved"; fi
    fi
  done < "/proc/$pid/cgroup"
fi
snapshot_quotas() {
  local current="$cgroup_path"
  while [[ "$current" == /sys/fs/cgroup || "$current" == /sys/fs/cgroup/* ]]; do
    printf '\nCGROUP=%s\n' "$current"
    for item in cpu.max cpu.stat cpuset.cpus.effective; do
      if [[ -r "$current/$item" ]]; then printf '%s\n' "$item"; cat "$current/$item"; fi
    done
    [[ "$current" == /sys/fs/cgroup ]] && break
    current="${current%/*}"
  done
}
snapshot_quotas > "$folder/renderer-cgroup-ancestors.before"
if command -v nvidia-smi >/dev/null; then
  nvidia-smi --query-gpu=name,driver_version --format=csv > "$folder/gpu.txt" 2>&1
  nvidia-smi dmon -s u -d 1 -c "$seconds" > "$folder/gpu-encoder-utilization.txt" 2>&1 &
  gpu_job=$!
else
  gpu_job=''
fi
sleep "$seconds"
if [[ -n "$gpu_job" ]]; then wait "$gpu_job" || true; fi
if [[ -n "$cpu_job" ]]; then wait "$cpu_job" || true; fi
snapshot_quotas > "$folder/renderer-cgroup-ancestors.after"
for file in cpu.max cpu.stat cpuset.cpus.effective; do
  if [[ -r "/sys/fs/cgroup/$file" ]]; then cp "/sys/fs/cgroup/$file" "$folder/$file.after"; fi
done
if [[ -f "$renderer_dir/logs/Player.log" ]]; then
  grep -E 'step=(Profile|Encoder.Selected|Simulcast)|StreamingPerf|StreamingWebRTC' \
    "$renderer_dir/logs/Player.log" | tail -n 500 > "$folder/publisher.txt"
fi
if [[ -f "$renderer_dir/logs/Native.log" ]]; then
  grep -E '\[BOM NVENC' "$renderer_dir/logs/Native.log" | tail -n 200 > "$folder/native.txt"
fi
printf 'UTC_END=%s\n' "$(date -u +%FT%TZ)" >> "$folder/time.txt"
printf 'VM measurements saved: %s. FE decoded/rendered FPS must be collected separately.\n' "$folder"
