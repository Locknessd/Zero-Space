"""Native verification runs in isolated processes; never dlopen stale and replaced FFIs together."""
import json
import os
from pathlib import Path
import shutil
import sys
from deploy_common import DeployError, digest, emit, run, utc, read_json
from deploy_manifest import NATIVE, duplicate_ffi


class NativeCapabilityBlocker(DeployError):
    pass


def quarantine_old_backups(root):
    root = Path(root).resolve()
    destination = root.parent / ".bom-native-backups" / root.name / ("legacy-" + utc().replace(":", ""))
    moved = set()
    for duplicate in duplicate_ffi(root):
        relative = duplicate.relative_to(root / "BomRenderer_Data/Plugins")
        if not relative.parts[0].startswith("bom-native-before-"):
            raise DeployError("Unrecognized duplicate native library; review before setup: " + str(duplicate))
        source = root / "BomRenderer_Data/Plugins" / relative.parts[0]
        if source in moved:
            continue
        destination.mkdir(parents=True, exist_ok=True, mode=0o700)
        target = destination / source.name
        if target.exists():
            raise DeployError("Backup collision; nothing was overwritten.")
        shutil.move(str(source), str(target))
        moved.add(source)
        emit("Native FFI Validation", "info", "Moved legacy backup outside Unity plugin scan paths.")


def parse_last_json(output):
    for line in reversed(output.splitlines()):
        try:
            value = json.loads(line)
            if isinstance(value, dict):
                return value
        except ValueError:
            pass
    raise DeployError("Native verifier returned no structured result.")


def verify(root, env, layers, require_v2=True):
    from deploy_profile import is_cpu
    if is_cpu():
        from deploy_cpu import verify_native
        return verify_native(root, env, layers)
    if layers != 3 or not require_v2:
        raise DeployError("Require current simulcast ABI v2, 3 layers and low854x480; no downgrade.")
    tools = Path(root) / "Tools/BomRenderer/Native"
    plugin = Path(root) / NATIVE
    _, abi = run([sys.executable, tools / "verify-plugin-abi.py", "--plugin", plugin], env=env)
    run([sys.executable, tools / "verify-simulcast-plugin.py", "--plugin", plugin,
         "--low-height", "480", "--low-kbps", env.get("LIVEKIT_VIDEO_LOW_BITRATE_KBPS", "1000"),
         "--medium-kbps", env.get("LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS", "2500")], env=env)
    code, nvenc = run([sys.executable, tools / "verify-nvenc-plugin.py", "--plugin", plugin,
                       "--sessions", str(layers)], env=env, check=False)
    result = parse_last_json(nvenc)
    if result.get("nvencCompiled") and result.get("policyAbi") == 1 and (
            not result.get("sdkNvencSessionAvailable") or
            result.get("simultaneousH264CapableSessionsOpened", 0) < layers):
        raise NativeCapabilityBlocker("Compiled NVENC is present but the VM cannot open the required " + str(layers) +
                                      " H264-capable sessions. Check driver/passthrough/session limits; no rebuild or CPU fallback.")
    if code or not result.get("nvencCompiled") or result.get("policyAbi") != 1:
        raise DeployError("NVENC_REQUIRED native verification failed; software fallback is forbidden.")
    return {"sha256": digest(plugin), "policyAbi": 1, "simulcastAbi": 2, "pipelineMetricsAbi": 1,
            "exact480Contract": 1,
            "configuredLayers": ["1920x1080", "1280x720", "854x480"],
            "sessionProbe": result, "abiProbe": parse_last_json(abi), "verifiedUtc": utc(),
            "activeWebRtcEncoderVerified": False}


def ensure(root, config, env, prepare_build=None):
    layers = 3
    require_v2 = True
    if config.get("LIVEKIT_VIDEO_SIMULCAST", "1") == "0" or config.get("LIVEKIT_VIDEO_LOW_HEIGHT", "480") != "480":
        raise DeployError("This production release requires three layers with 480p on ABI2.")
    try:
        result = verify(root, env, layers, require_v2)
        from deploy_profile import is_cpu
        emit("Native FFI Validation", "done", "Installed native FFI passes CPU ABI/dependency checks; active encoder unverified."
             if is_cpu() else "Installed native FFI already passes policy, ABI and session checks.")
        return result
    except NativeCapabilityBlocker:
        raise
    except (DeployError, OSError, ValueError):
        emit("Native FFI Validation", "info", "Native rebuild is required; the current plugin is preserved until verification.")
    if read_json(Path(root) / "build-manifest.json", {}).get("distribution", {}).get("kind") == "public-runtime":
        raise DeployError("BLOCKED_NATIVE_DISTRIBUTION: public prebuilt FFI failed verification. "
                          "No private native source fetch, software fallback or Unity startup is allowed.")
    if prepare_build:
        prepare_build()
    build_env = dict(env)
    build_env.update(BOM_RENDERER_DIR=str(root), BOM_NATIVE_TOOLS_DIR=str(Path(root) / "Tools/BomRenderer/Native"))
    from deploy_profile import is_cpu
    mode = "SOFTWARE" if is_cpu() else "NVENC_REQUIRED"
    run(["bash", Path(root) / "Tools/BomRenderer/Native/install-native-plugin.sh", "--mode", mode,
         "--layers", str(layers)], env=build_env, stream=True)
    return verify(root, env, layers, require_v2)
