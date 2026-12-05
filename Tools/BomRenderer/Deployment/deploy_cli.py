#!/usr/bin/env python3
"""Local/runtime entry point; no remote connections are initiated by this tool."""
import argparse
import json
import os
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from deploy_common import DeployError, emit, redact


def main():
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["setup", "start", "stop", "restart", "status", "preflight", "logs"])
    parser.add_argument("--root", required=True, type=Path)
    parser.add_argument("--stable-path", type=Path)
    parser.add_argument("--user")
    parser.add_argument("--skip-dependencies", action="store_true")
    parser.add_argument("--quality", choices=["preserve", "sharp"], default="preserve")
    parser.add_argument("--mode", choices=["NVENC_REQUIRED", "SOFTWARE"])
    parser.add_argument("--layers", choices=["1", "3"])
    parser.add_argument("--boot", action="store_true")
    parser.add_argument("--wait", type=int, default=0)
    args = parser.parse_args()
    from deploy_profile import is_cpu, is_auto
    if is_auto() and args.mode is not None:
        raise DeployError("AUTO selects the device during setup. Use BOM_RENDERER_DEVICE=AUTO/GPU/CPU instead of --mode.")
    if args.mode is not None and args.mode != ("SOFTWARE" if is_cpu() else "NVENC_REQUIRED"):
        raise DeployError("--mode conflicts with the selected immutable GPU/CPU package.")
    if sys.platform != "linux":
        raise DeployError("Runtime deployment commands require the actual Linux host.")
    if args.action == "setup":
        from deploy_setup import setup
        value = setup(args.root, args.stable_path, args.user, args.skip_dependencies, args.quality, args.layers)
    elif args.action == "preflight":
        from deploy_preflight import preflight
        value = preflight(args.root)
    elif args.action in {"start", "stop", "restart"}:
        from deploy_services import start, stop
        if args.action in {"stop", "restart"}:
            stop(args.root)
        if args.action in {"start", "restart"}:
            start(args.root, args.boot)
        value = {"status": "command-completed", "mediaVerified": False}
    elif args.action == "logs":
        from deploy_common import read_env, renderer_env
        read_env(renderer_env(args.root))
        log = args.root / "logs/Player.log"
        if log.is_file():
            with log.open("rb") as source:
                source.seek(max(0, log.stat().st_size - 64000))
                for line in source.read().decode("utf-8", "replace").splitlines()[-100:]:
                    print(redact(line), flush=True)
        return 0
    else:
        from deploy_health import status, wait_healthy
        value = wait_healthy(args.root, min(300, args.wait)) if args.wait else status(args.root)
    if args.action == "status":
        for name, layer in value.get("simulcast", {}).get("layers", {}).items():
            emit("Video Layer " + name, layer["status"],
                 "RID=" + str(layer["rid"]) + " encodedFps=" + str(layer["encodeFps"]) +
                 " outboundFps=" + str(layer["outboundFps"]) +
                 " hardwareVerified=" + str(layer["hardwareEncodingVerified"]))
    print(json.dumps({"type": "result", "result": value}), flush=True)
    if args.action == "status":
        return 0 if value["status"] == "healthy" else 3 if value["status"] == "pending-media" else 1
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (DeployError, OSError, ValueError, KeyError) as error:
        emit("Error", "failed", str(error))
        raise SystemExit(1)
