"""Optional systemd boot dependency: restore scoped GPU display/audio before the renderer starts."""
import argparse
import os
from pathlib import Path
import sys

sys.path.insert(0, str(Path(__file__).resolve().parent))
from deploy_audio import ensure_audio
from deploy_common import DeployError, emit, patch_env, read_env, setup_state, write_json
from deploy_display import ensure_display
from deploy_gpu import native_environment


def main():
    os.umask(0o077)
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", required=True, type=Path)
    root = parser.parse_args().root.resolve(strict=True)
    state = setup_state(root)
    if not state or state.get("setupPending"):
        raise DeployError("Complete setup is required before boot resource recovery.")
    path = root / "renderer.env"
    config = read_env(path)
    env = native_environment(root, config)
    state["display"] = ensure_display(Path(state["sharedDir"]), env, state["rendererUser"])
    state["audio"] = ensure_audio(Path(state["sharedDir"]), env, state["rendererUser"])
    generated = {key: env[key] for key in ["DISPLAY", "XAUTHORITY", "PULSE_RUNTIME_PATH", "PULSE_SERVER", "PULSE_SINK"]
                 if key in env and env[key] != config.get(key)}
    if generated:
        patch_env(path, generated, replace=True)
    write_json(root / "setup-state.json", state)
    import pwd
    account = pwd.getpwnam(state["rendererUser"])
    os.chown(path, account.pw_uid, account.pw_gid)
    os.chown(root / "setup-state.json", account.pw_uid, account.pw_gid)
    emit("Boot Resources", "done", "Scoped NVIDIA X11/audio usable; no native replacement or Unity startup.")


if __name__ == "__main__":
    try:
        main()
    except (DeployError, OSError, ValueError, KeyError) as error:
        emit("Boot Resources", "failed", str(error))
        raise SystemExit(1)
