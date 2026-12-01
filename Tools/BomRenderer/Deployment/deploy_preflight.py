"""Launch checks use current hashes and setup attestations, never driver/session labels alone."""
import os
from pathlib import Path
from deploy_common import DeployError, digest, read_env, renderer_env, setup_state
from deploy_display import inspect
from deploy_manifest import NATIVE, duplicate_ffi, validate
from deploy_process import renderer_conflicts, find_renderer
from deploy_profile import validate as validate_profile


def preflight(root):
    root = Path(root).resolve(strict=True)
    state = setup_state(root)
    if not state:
        raise DeployError("Setup attestation is missing. Run sudo bash ./setup-vps.sh first.")
    validate(root, runtime=True)
    config = read_env(renderer_env(root))
    validate_profile(config)
    if config.get("LIVEKIT_VIDEO_ENCODER", "NVENC_REQUIRED") != "NVENC_REQUIRED":
        raise DeployError("Production launch requires NVENC_REQUIRED; software fallback was not selected.")
    if config.get("LIVEKIT_VIDEO_CODEC", "H264").upper() != "H264":
        raise DeployError("Production launch requires H264.")
    if duplicate_ffi(root) or digest(root / NATIVE) != state.get("native", {}).get("sha256"):
        raise DeployError("Native FFI changed or is duplicated. Re-run setup before starting.")
    if state.get("native", {}).get("policyAbi") != 1:
        raise DeployError("Strict native NVENC policy has not been verified.")
    layers = 3
    native = state["native"]
    if native.get("sessionProbe", {}).get("simultaneousH264CapableSessionsOpened", 0) < layers:
        raise DeployError("Current layer count exceeds the verified native session capacity; rerun setup.")
    if native.get("simulcastAbi") != 2 or native.get("pipelineMetricsAbi") != 1 or native.get("exact480Contract") != 1:
        raise DeployError("480p requires current ABI v2 and pipeline metrics ABI1; rerun setup. No ABI downgrade.")
    if find_renderer(root) or renderer_conflicts(config):
        raise DeployError("Another renderer process is already running; duplicate publication was refused.")
    if not inspect(dict(os.environ, **config), state["rendererUser"]):
        raise DeployError("NVIDIA X11/authentication is no longer usable by the renderer user. Re-run setup.")
    return state
