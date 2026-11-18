#!/usr/bin/env bash
# Optional exit observer. Keep the existing renderer launcher and its lock/configuration unchanged.
set -u
umask 077
build_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
mkdir -p "$build_dir/logs"
observer_log="$build_dir/logs/renderer-exit-$(date -u +%Y%m%dT%H%M%SZ)-$$.log"
child_pid=''
last_forwarded_signal=none

record() {
  printf '[BOM process] utc=%s observerPid=%s %s\n' "$(date -u +%FT%TZ)" "$$" "$*" | tee -a "$observer_log"
}

forward_signal() {
  last_forwarded_signal="$1"
  record "observerReceived=$1 childPid=$child_pid forwarding=true"
  if [[ -n "$child_pid" ]] && kill -0 "$child_pid" 2>/dev/null; then
    kill -s "$1" "$child_pid" 2>/dev/null || true
  fi
}

trap 'forward_signal TERM' TERM
trap 'forward_signal INT' INT
trap 'forward_signal HUP' HUP
trap 'forward_signal QUIT' QUIT

bash "$build_dir/run-renderer.sh" "$@" &
child_pid=$!
record "started childPid=$child_pid; arguments and credentials omitted"

# A trap can interrupt wait before the child exits. Continue waiting for the same process.
status=0
while true; do
  wait "$child_pid"
  status=$?
  if ! kill -0 "$child_pid" 2>/dev/null; then break; fi
done
record "childPid=$child_pid exitStatus=$status lastForwardedSignal=$last_forwarded_signal"
record 'Exit status alone does not identify the requester; correlate Unity lifecycle and strace/supervisor logs.'
exit "$status"
