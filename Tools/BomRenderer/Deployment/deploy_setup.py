"""Idempotent userspace setup, without starting the Unity renderer."""
import os
from pathlib import Path
import pwd
import stat
import sys
from deploy_audio import ensure_audio
from deploy_common import DeployError, digest, emit, patch_env, read_env, read_json, safe_root, utc, write_json
from deploy_dependencies import native_dependencies, runtime_dependencies
from deploy_display import ensure_display, as_user
from deploy_gpu import gpu_check, native_environment
from deploy_manifest import validate
from deploy_native import ensure as ensure_native, quarantine_old_backups, verify
from deploy_process import find_renderer
from deploy_profile import configure as configure_profile, is_cpu

DEFAULTS = {"BOM_RENDERER_MODE": "1", "BOM_SOCKET_URL": "https://bom.0space.ai",
            "LIVEKIT_TOKEN_ENDPOINT": "https://bom.0space.ai/api/livekit/publisher-token",
            "LIVEKIT_VIDEO_WIDTH": "1920", "LIVEKIT_VIDEO_HEIGHT": "1080", "LIVEKIT_VIDEO_FPS": "60",
            "LIVEKIT_VIDEO_BITRATE_KBPS": "6500", "LIVEKIT_VIDEO_CODEC": "H264",
            "LIVEKIT_VIDEO_ENCODER": "NVENC_REQUIRED", "LIVEKIT_REQUIRE_HARDWARE": "1",
            "LIVEKIT_REQUIRE_HARDWARE_RENDERING": "1", "LIVEKIT_VIDEO_SIMULCAST": "1",
            "LIVEKIT_VIDEO_LOW_HEIGHT": "480", "LIVEKIT_GPU_I420": "0", "LIVEKIT_AUDIO_ENABLED": "1",
            "SDL_IM_MODULE": "none", "XMODIFIERS": "@im=none"}


def prepare_permissions(root, shared, username):
    account = pwd.getpwnam(username)
    shared.mkdir(parents=True, exist_ok=True, mode=0o700)
    for folder in [shared, shared / "logs"]:
        folder.mkdir(exist_ok=True, mode=0o700)
        if os.geteuid() == 0:
            os.chown(folder, account.pw_uid, account.pw_gid)
    for path in [root / "BomRenderer.x86_64", *root.rglob("*.sh")]:
        if path.is_file():
            path.chmod(path.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)


def setup(root, stable=None, username=None, skip_dependencies=False, quality="preserve", layers=None):
    if sys.version_info < (3, 10):
        raise DeployError("Deployment requires actual Python 3.10 or newer.")
    root = Path(root).resolve(strict=True)
    stable = safe_root(stable or root)
    if find_renderer(root):
        raise DeployError("Stop this renderer before setup; its native plugin was not modified.")
    username = username or os.environ.get("SUDO_USER") or pwd.getpwuid(os.geteuid()).pw_name
    account = pwd.getpwnam(username)
    shared = Path(str(stable) + ".shared")
    emit("Build Validation", "running", "Checking immutable release hashes and tools.")
    quarantine_old_backups(root)
    manifest = validate(root, runtime=(root / "setup-state.json").is_file())
    public_runtime = manifest.get("distribution", {}).get("kind") == "public-runtime"
    if public_runtime and manifest.get("distribution", {}).get("nativeStatus") == "BLOCKED_NATIVE_DISTRIBUTION":
        raise DeployError("BLOCKED_NATIVE_DISTRIBUTION: release has no attested production native FFI; nothing started.")
    prepare_permissions(root, shared, username)
    config_path = root / "renderer.env"
    if not config_path.is_file():
        for candidate in [shared / "renderer.env", stable / "renderer.env"]:
            if candidate.is_file() and candidate.resolve() != config_path.resolve():
                import shutil
                shutil.copyfile(candidate, config_path)
                os.chmod(config_path, 0o600)
                break
    config = read_env(config_path)
    if not (config.get("BOM_RENDERER_TOKEN") or config.get("RENDERER_TOKEN") or
            (root / "BomRenderer.local.json").is_file()):
        raise DeployError("Renderer credential is missing. Select a private renderer.env in the deployment UI; no token was invented.")
    patch_env(config_path, DEFAULTS)
    if layers and layers != "3":
        raise DeployError("This release requires exactly three NVENC layers; single-layer fallback is refused.")
    configure_profile(config_path)
    if quality == "sharp":
        patch_env(config_path, {"LIVEKIT_VIDEO_BITRATE_KBPS": "6500"}, replace=True)
    config = read_env(config_path)
    expected_encoder = "SOFTWARE" if is_cpu() else "NVENC_REQUIRED"
    if config.get("LIVEKIT_VIDEO_ENCODER") != expected_encoder or config.get("LIVEKIT_VIDEO_CODEC") != "H264":
        raise DeployError("Selected device requires H264/" + expected_encoder + ". Re-run setup; no silent mode change.")
    env = native_environment(root, config)
    if is_cpu():
        from deploy_cpu import system_check
        gpu = system_check(env)
    else:
        gpu = gpu_check(env)
    if not skip_dependencies:
        runtime_dependencies(env)
        if is_cpu():
            from deploy_cpu import install_dependencies
            install_dependencies(env)
    display = ensure_display(shared, env, username)
    audio = ensure_audio(shared, env, username)
    changed = {key: env[key] for key in ["DISPLAY", "XAUTHORITY", "PULSE_RUNTIME_PATH", "PULSE_SERVER", "PULSE_SINK"]
               if key in env and config.get(key) != env[key]}
    if changed:
        patch_env(config_path, changed, replace=True)
    config = read_env(config_path)
    env = native_environment(root, config)
    old_state_path = stable / "setup-state.json"
    if stable.exists() and stable.resolve() != root and not public_runtime:
        import shutil
        old_state = read_json(old_state_path, {})
        old_plugin = stable / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
        expected = old_state.get("native", {}).get("sha256")
        if old_plugin.is_file() and not old_plugin.is_symlink() and (not expected or digest(old_plugin) == expected):
            shutil.copyfile(old_plugin, root / "BomRenderer_Data/Plugins/liblivekit_ffi.so")
            emit("Native FFI Validation", "info", "Copied previous native candidate into staging; ABI/policy/session probes are still required.")
    plugin = root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"
    pending = {"schema": 1, "buildId": manifest["buildId"], "setupPending": True,
               "native": {"sha256": digest(plugin), "policyAbi": 0}}
    write_json(root / "setup-state.json", pending)
    try:
        native = ensure_native(root, config, env, None if skip_dependencies else
                               lambda: native_dependencies(root, gpu["ubuntu"], env, require_cuda=not is_cpu()))
    finally:
        # Failed/interrupted setup is retryable, but an unverified candidate cannot pass launch preflight.
        pending["native"]["sha256"] = digest(plugin)
        write_json(root / "setup-state.json", pending)
    from deploy_common import renderer_id
    identity = renderer_id(config)
    lock = Path("/run/lock/bom-arena-renderer" + ("-" + identity if identity else "") + ".lock")
    for owned_lock in [lock, root / ".bom-renderer.lock"]:
        if not owned_lock.exists():
            owned_lock.touch(mode=0o600)
        if os.geteuid() == 0:
            os.chown(owned_lock, account.pw_uid, account.pw_gid)
    patch_env(config_path, {"BOM_RENDERER_GLOBAL_LOCK": str(lock)}, replace=True)
    if public_runtime:
        public_logs = shared / "logs" / ("runtime-" + root.name)
        public_logs.mkdir(parents=True, exist_ok=True, mode=0o700)
        log_link = root / "logs"
        if not log_link.exists() and not log_link.is_symlink():
            log_link.symlink_to(public_logs, target_is_directory=True)
        elif not log_link.is_symlink() or log_link.resolve() != public_logs.resolve():
            raise DeployError("Existing public runtime log path differs; preserve/review it before setup.")
    (root / "logs").mkdir(exist_ok=True, mode=0o700)
    if os.geteuid() == 0:
        os.chown(root / "logs", account.pw_uid, account.pw_gid)
    if account.pw_uid and os.geteuid() == 0:
        # Probe the installed library as the exact final service user, without token arguments.
        public_env = {key: value for key, value in env.items() if "TOKEN" not in key and "SECRET" not in key}
        layers = "1" if config.get("LIVEKIT_VIDEO_SIMULCAST") == "0" else "3"
        if is_cpu():
            as_user(["python3", root / "Tools/BomRenderer/Native/verify-software-plugin.py", "--plugin",
                     root / "BomRenderer_Data/Plugins/liblivekit_ffi.so"], public_env, username)
        else:
            as_user(["python3", root / "Tools/BomRenderer/Native/verify-nvenc-plugin.py", "--plugin",
                     root / "BomRenderer_Data/Plugins/liblivekit_ffi.so", "--sessions", layers], public_env, username)
    if os.geteuid() == 0:
        os.chown(config_path, account.pw_uid, account.pw_gid)
    state = {"schema": 1, "setupUtc": utc(), "stablePath": str(stable), "sharedDir": str(shared),
             "rendererUser": username, "buildId": manifest["buildId"], "gpu": gpu, "display": display,
             "audio": audio, "native": native, "runtimeVariant": "CPU" if is_cpu() else "GPU",
             "unityStarted": False, "liveMediaVerified": False}
    from deploy_profile import PROFILE
    state["packageRuntimeVariant"] = PROFILE.get("runtimeVariant", "GPU")
    write_json(root / "setup-state.json", state)
    if os.geteuid() == 0:
        os.chown(root / "setup-state.json", account.pw_uid, account.pw_gid)
    emit("Setup", "done", state["runtimeVariant"] + "/X11/native setup passed. Unity not started; media unverified.")
    return state
