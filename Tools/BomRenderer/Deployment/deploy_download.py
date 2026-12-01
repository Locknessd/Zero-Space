"""Install a hash-verified public release; credentials stay on the VM and transaction survives SSH loss."""
import argparse
import fcntl
import getpass
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import time
from deploy_common import DeployError, emit, patch_env, read_env, read_json, safe_root, utc, write_json
from deploy_manifest import validate


def configure_renderer_id(private, stable, requested=None):
    from deploy_common import renderer_id
    saved = read_env(private)
    current = read_env(stable / "renderer.env")
    previous = renderer_id(current) or renderer_id(saved)
    if renderer_id(current) and renderer_id(saved) and renderer_id(current) != renderer_id(saved):
        raise DeployError("Saved and active renderer IDs differ; no identity was changed.")
    if requested is None and not previous and "BOM_RENDERER_ID" not in current and "BOM_RENDERER_ID" not in saved:
        if not sys.stdin.isatty():
            raise DeployError("Select a stable renderer ID interactively or pass --renderer-id (empty means legacy).")
        requested = input("Stable renderer ID (gpu1 / gpu2, empty = legacy): ")
    chosen = previous if requested is None else renderer_id({"BOM_RENDERER_ID":requested})
    if previous and chosen != previous:
        raise DeployError("Existing renderer ID differs. Preserve it or deploy to a separate installation root.")
    patch_env(private, {"BOM_RENDERER_ID":chosen}, replace=True)
    return chosen


def prepare_private(stage, stable, requested=None):
    shared = Path(str(stable)+".shared")
    shared.mkdir(parents=True, exist_ok=True, mode=0o700)
    private = shared / "renderer.env"
    if not private.is_file():
        old = stable / "renderer.env"
        if old.is_file():
            shutil.copyfile(old, private)
            private.chmod(0o600)
        elif (stable / "BomRenderer.local.json").is_file():
            # Existing local JSON is copied by the existing release transaction; no secret prompt is needed.
            if requested is None:
                return None
            patch_env(private, {})
        else:
            if not sys.stdin.isatty():
                raise DeployError("Private configuration missing; run interactively through PuTTY.")
            value = getpass.getpass("BOM_RENDERER_TOKEN (hidden, supplied by your backend): ")
            if not value:
                raise DeployError("Renderer credential is required; no token was invented.")
            patch_env(private, {"BOM_RENDERER_MODE":"1", "BOM_RENDERER_TOKEN":value})
            del value
    configure_renderer_id(private, stable, requested)
    read_env(private)  # Register redactions; never print private assignments.
    handle, temporary = tempfile.mkstemp(prefix="runtime-config-", dir=shared)
    os.close(handle)
    shutil.copyfile(private, temporary)
    os.chmod(temporary, 0o600)
    return temporary


def worker(request_path):
    request = read_json(request_path)
    stable = safe_root(request["stable"])
    from deploy_release import deploy
    state_path = Path(request["state"])
    result = {"version":request["version"], "startedUtc":utc(), "status":"CONFIGURED"}
    try:
        with Path(str(stable)+".deploy.lock").open("a") as lock:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            health = deploy(Path(request["stage"]), stable, request["user"],
                            supplied=request.get("privateTransport"), replace=True, boot=request["boot"])
        result.update(status="THREE_LAYERS_VERIFIED" if health["status"] == "healthy" else "PENDING_MEDIA_VALIDATION",
                      health=health, completedUtc=utc(), exitCode=0, frontendVerified=False)
    except BaseException as error:
        from deploy_common import redact
        result.update(status="FAILED", error=redact(str(error)), completedUtc=utc(), exitCode=1,
                      note="Inspect rollback/transaction log; no runtime success is claimed.")
    finally:
        write_json(state_path, result)
    print(json.dumps({"type":"result", "result":result}), flush=True)
    return result["exitCode"]


def install(stage, stable, tag, takeover=False, handover=False, boot=False, renderer=None):
    stage = Path(stage).resolve(strict=True)
    stable = safe_root(stable)
    manifest = validate(stage)
    if manifest.get("distribution", {}).get("nativeStatus") != "NATIVE_ARTIFACT_ATTESTED":
        raise DeployError("BLOCKED_NATIVE_DISTRIBUTION: public archive has no attested native FFI.")
    from deploy_download_state import resume_record
    shared = Path(str(stable)+".shared")
    running = resume_record(shared, stable, tag)
    if running:
        print("[07] Resuming monitoring of the existing detached deployment.", flush=True)
        return monitor(Path(running["log"]), Path(running["state"]))
    if stable.exists() and not stable.is_symlink() and not takeover:
        raise DeployError("LEGACY_INSTALLATION: explicit --takeover-existing approval is required.")
    private_transport = prepare_private(stage, stable, renderer)
    from deploy_common import renderer_id
    identity = renderer_id(read_env(private_transport)) if private_transport else ""
    if not identity and not handover:
        if not sys.stdin.isatty() or input("Confirm previous VPS publisher is stopped and activate this publisher? [y/N] ").lower() != "y":
            raise DeployError("Publisher handover was not authorized. Local PID locks cannot enforce a cross-VPS lease.")
    import pwd
    user = os.environ.get("SUDO_USER") or pwd.getpwuid(os.geteuid()).pw_name
    logs = shared / "logs"
    logs.mkdir(parents=True, exist_ok=True, mode=0o700)
    transaction = str(time.time_ns())
    request_path = shared / ("transaction-"+transaction+".json")
    state = shared / ("result-"+transaction+".json")
    log = logs / ("deployment-"+transaction+".log")
    request = {"stage":str(stage), "stable":str(stable), "version":tag, "user":user, "boot":boot,
               "privateTransport":private_transport, "state":str(state)}
    write_json(request_path, request)
    with log.open("ab") as output:
        process = subprocess.Popen([sys.executable, Path(__file__).resolve(), "--worker", request_path],
                                   stdin=subprocess.DEVNULL, stdout=output, stderr=subprocess.STDOUT,
                                   start_new_session=True)
    from deploy_process import identity
    write_json(shared / "active-transaction.json", {"pid":process.pid, "process":identity(process.pid),
               "request":str(request_path), "state":str(state), "log":str(log), "version":tag,
               "previousRelease":str(stable.resolve()) if stable.exists() else None})
    print("[07] Detached transaction started. Reconnect safely using log: " + str(log), flush=True)
    return monitor(log, state)


def monitor(log, state):
    started = time.monotonic()
    stages = {"Dependency Installation":7, "GPU Detection":2, "X11":8, "Display":8,
              "Native FFI Validation":9, "Simulcast Profile":11, "Renderer Startup":12,
              "Health Checks":14, "Rollback":15, "Setup":10}
    with log.open(encoding="utf-8", errors="replace") as output:
        while not state.is_file():
            line = output.readline()
            if not line:
                time.sleep(.5)
                continue
            try:
                row = json.loads(line)
                number = stages.get(row.get("stage"), 7)
                message = row.get("message", line.rstrip())
                print(f"[{number:02d}] +{time.monotonic()-started:.0f}s {message}", flush=True)
            except ValueError:
                print("[09] " + line.rstrip(), flush=True)
    result = read_json(state)
    print("[15] Deployment summary: " + json.dumps(result), flush=True)
    return result.get("exitCode", 1)


if __name__ == "__main__":
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--worker", type=Path)
    parser.add_argument("--stage", type=Path)
    parser.add_argument("--stable", type=Path)
    parser.add_argument("--version")
    parser.add_argument("--takeover-existing", action="store_true")
    parser.add_argument("--confirm-publisher-handover", action="store_true")
    parser.add_argument("--boot", action="store_true")
    parser.add_argument("--renderer-id")
    args = parser.parse_args()
    try:
        raise SystemExit(worker(args.worker) if args.worker else install(args.stage, args.stable, args.version,
                         args.takeover_existing, args.confirm_publisher_handover, args.boot, args.renderer_id))
    except (DeployError, OSError, ValueError) as error:
        from deploy_common import redact
        print("Deployment blocked: " + redact(str(error)), file=sys.stderr)
        raise SystemExit(1)
