"""Staged release transaction. Old files/configuration remain available for rollback."""
import argparse
import contextlib
import fcntl
import os
from pathlib import Path
import shutil
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from deploy_common import DeployError, emit, read_json, safe_root, utc, write_json
from deploy_health import wait_healthy
from deploy_manifest import validate
from deploy_process import renderer_conflicts, find_renderer, terminate
from deploy_services import configure, start, stop
from deploy_setup import setup


def switch_link(stable, release):
    temporary = stable.with_name(stable.name + ".activate-" + str(os.getpid()))
    temporary.symlink_to(release, target_is_directory=True)
    os.replace(temporary, stable)


def stop_old(root):
    if (root / "setup-state.json").is_file():
        stop(root)
        return
    # A shell/tmux/provider supervisor may restart much later; a short wait cannot prove it was stopped.
    if find_renderer(root):
        raise DeployError("Legacy renderer has no managed service metadata. Stop its original supervisor/renderer "
                          "before the first migration; no process was killed and the new release was not activated.")


def copy_configuration(stable, stage, supplied=None, replace=False):
    existing = stable / "renderer.env"
    if supplied and existing.is_file() and not replace:
        raise DeployError("Replacing an existing production renderer.env requires explicit confirmation.")
    source = Path(supplied) if supplied else existing
    if source.is_file():
        shutil.copyfile(source, stage / "renderer.env")
        os.chmod(stage / "renderer.env", 0o600)
        from deploy_common import read_env, renderer_id, patch_env
        previous_id = renderer_id(read_env(existing))
        next_id = renderer_id(read_env(stage / "renderer.env"))
        if previous_id and next_id and previous_id != next_id:
            raise DeployError("Existing renderer ID must be preserved during redeployment.")
        if previous_id and not next_id:
            patch_env(stage / "renderer.env", {"BOM_RENDERER_ID":previous_id}, replace=True)
    local = stable / "BomRenderer.local.json"
    if local.is_file():
        shutil.copyfile(local, stage / local.name)
        os.chmod(stage / local.name, 0o600)


def deploy(stage, stable, username, supplied=None, replace=False, boot=False, wait=120):
    stable = safe_root(stable)
    stage = Path(stage).resolve(strict=True)
    releases = Path(str(stable) + ".releases")
    if stage.parent != releases.resolve():
        raise DeployError("Stage must be an immediate child of the dedicated .releases directory.")
    validate(stage)
    old = stable.resolve(strict=True) if stable.exists() else None
    copy_configuration(stable, stage, supplied, replace)
    setup(stage, stable, username)
    if supplied:
        Path(supplied).unlink()  # Uploaded private transport file; release copy remains 0600.
    prepared_service = configure(stage, boot)  # Verify/install/reload before interrupting an old release.
    legacy = bool(old and not stable.is_symlink())
    if old:
        stop_old(old)
    from deploy_common import read_env, renderer_env
    if renderer_conflicts(read_env(renderer_env(stage))):
        raise DeployError("Another publisher is still running. New release was not activated.")
    if legacy:
        old = releases / ("legacy-" + utc().replace(":", ""))
        stable.rename(old)
    try:
        switch_link(stable, stage)
        start(stage, boot, prepared=prepared_service)
        health = wait_healthy(stage, wait)
        if health["status"] not in {"healthy", "pending-media"}:
            raise DeployError("Required startup/media health failed: " + health["status"])
        write_json(Path(str(stable) + ".shared") / "release.json",
                   {"current": str(stage), "previous": str(old) if old else None, "utc": utc()})
        emit("Health Checks", health["status"],
             "Three actual NVENC RID layers (1080/720/480) verified in the same stats batch; stable60/FE still unverified."
             if health["status"] == "healthy" else
             "PENDING VM VALIDATION: all three actual NVENC RID layers have not been observed. Keep viewers subscribed and check status.")
        return health
    except BaseException as failure:
        try:
            stop(stage)
        except Exception as stop_error:
            raise DeployError("Deployment failed: " + str(failure) +
                              "; rollback stop failed: " + str(stop_error)) from failure
        if find_renderer(stage):
            raise DeployError("Failed release could not be stopped; previous release is preserved but was not started.")
        if old:
            switch_link(stable, old)
            if (old / "setup-state.json").is_file():
                start(old, boot)
            else:
                emit("Rollback", "pending", "Legacy files restored; restart its original supervisor explicitly.")
            emit("Rollback", "done", "Previous release/config/native restored; failed release retained.")
        else:
            with contextlib.suppress(FileNotFoundError):
                stable.unlink()
        raise


def main():
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--stage", required=True, type=Path)
    parser.add_argument("--stable", required=True, type=Path)
    parser.add_argument("--user", required=True)
    parser.add_argument("--env", type=Path)
    parser.add_argument("--replace-env", action="store_true")
    parser.add_argument("--boot", action="store_true")
    args = parser.parse_args()
    stable = safe_root(args.stable)
    lock = Path(str(stable) + ".deploy.lock")
    with lock.open("a") as handle:
        fcntl.flock(handle, fcntl.LOCK_EX | fcntl.LOCK_NB)
        result = deploy(args.stage, stable, args.user, args.env, args.replace_env, args.boot)
        import json
        print(json.dumps({"type": "result", "result": result}), flush=True)
    return 0


if __name__ == "__main__":
    try:
        raise SystemExit(main())
    except (DeployError, OSError, ValueError, KeyError) as error:
        emit("Deployment", "failed", str(error))
        raise SystemExit(1)
