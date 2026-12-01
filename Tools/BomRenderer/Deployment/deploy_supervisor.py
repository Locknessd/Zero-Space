"""Detached fallback for containers without systemd. Only the renderer child is restarted/signalled."""
import argparse
import os
from pathlib import Path
import signal
import subprocess
import sys
import time
from deploy_common import read_json, write_json, utc
from deploy_process import identity


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--shared", required=True, type=Path)
    args = parser.parse_args()
    stopping = False
    child = None

    def stop(signum, frame):
        nonlocal stopping
        stopping = True
        if child and child.poll() is None:
            child.send_signal(signal.SIGTERM)

    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    env = dict(os.environ, BOM_RENDERER_SHARED_DIR=str(args.shared),
               BOM_RENDERER_ENV=str(args.root / "renderer.env"))
    state = args.shared / "supervisor.json"
    restarts = []
    while not stopping:
        write_json(state, {"supervisor": identity(os.getpid()), "utc": utc(), "root": str(args.root)})
        child = subprocess.Popen(["bash", str(args.root / "run-renderer.sh")], cwd=args.root, env=env,
                                 stdin=subprocess.DEVNULL)
        child.wait()
        if stopping:
            break
        now = time.monotonic()
        restarts = [stamp for stamp in restarts if now - stamp < 120] + [now]
        if len(restarts) >= 5:
            print("Renderer restart limit reached; inspect Player.log/configuration.", flush=True)
            return 1
        time.sleep(3)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
