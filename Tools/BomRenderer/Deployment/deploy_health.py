"""Evidence-based status. A started process or session probe alone never proves live hardware video."""
import datetime
import os
from pathlib import Path
import re
import sys
import time
from deploy_common import digest, read_env, read_json, redact, renderer_env, setup_state, utc
from deploy_manifest import NATIVE, duplicate_ffi
from deploy_process import find_renderer, loaded_ffi
from deploy_host_status import current as host_status
from deploy_layers import layers as layer_evidence
from deploy_profile import is_cpu


def log_rows(root):
    sys.path.insert(0, str(Path(root) / "Tools/BomRenderer"))
    import importlib.util
    spec = importlib.util.spec_from_file_location("bom_status_summary", Path(root) /
                                                 "Tools/BomRenderer/summarize-vfx-performance.py")
    parser = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(parser)
    path = Path(root) / "logs/Player.log"
    if not path.is_file():
        return [], []
    with path.open("rb") as stream:
        stream.seek(max(0, path.stat().st_size - 2 * 1024 * 1024))
        lines = stream.read().decode("utf-8", "replace").splitlines()
    return lines, [row for line in lines if (row := parser.parse_line(line))]


def number(value):
    try:
        return float(value)
    except (TypeError, ValueError):
        return None


def recent(row, seconds=20):
    try:
        stamp = datetime.datetime.fromisoformat(row["utc"].replace("Z", "+00:00"))
        return 0 <= (datetime.datetime.now(datetime.timezone.utc) - stamp).total_seconds() <= seconds
    except (KeyError, ValueError, TypeError):
        return False


def status(root):
    root = Path(root).resolve()
    from deploy_profile import activate, PROFILE
    activate(read_env(renderer_env(root)))
    processes = find_renderer(root)
    lines, rows = log_rows(root)
    current = [row for row in rows if recent(row)]
    perf = next((row for row in reversed(current) if row["tag"] == "StreamingPerf"), {})
    rtc = [row for row in current if row["tag"] == "StreamingWebRTC"][-12:]
    software = is_cpu()
    layer_status = layer_evidence(rtc, software=software)
    graphics = next((row for row in reversed(rows) if row["tag"] == "Graphics"), {})
    native_path = root / NATIVE
    state = setup_state(root)
    expected_hash = state.get("native", {}).get("sha256")
    actual_hash = digest(native_path) if native_path.is_file() else None
    maps = loaded_ffi(processes[0]["pid"]) if len(processes) == 1 else []
    intended = str(native_path.resolve())
    native_ok = len(maps) == 1 and maps[0] == intended and expected_hash == actual_hash
    duplicate = [str(path.relative_to(root)) for path in duplicate_ffi(root)]
    encoded = [row for row in rtc if (number(row.get("encodedInWindow")) or 0) > 0]
    hardware = any(row.get("hardwareEncoding") == "true" and "nvidia" in row.get("encoderName", "").lower() and
                   row.get("selectedBackend") == "EncoderBackendNvenc" for row in encoded)
    wrong_encoder = any(row.get("hardwareEncoding") == ("true" if software else "false") for row in encoded)
    gpu_name = perf.get("gpuName") or graphics.get("name", "")
    gpu_ok = "nvidia" in gpu_name.lower() and not re.search(r"llvmpipe|softpipe|swrast", gpu_name, re.I)
    rendering_ok = "llvmpipe" in gpu_name.lower() if software else gpu_ok
    capture = number(perf.get("captureFps")) or 0
    submission = number(perf.get("ffiSubmittedFps")) or 0
    states = [line for line in lines if re.search(
        r"\[LiveKitPublisher\] (Connected|Publishing|Disconnected|Reconnecting|Connecting)", line)]
    connected = bool(re.search(r"\[LiveKitPublisher\] (Connected|Publishing)", states[-1])) if states else bool(encoded)
    published = connected and (bool(states and "[LiveKitPublisher] Publishing" in states[-1]) or
                               any("[LiveKitPublisher] Video published:" in line for line in lines) or
                               any(row.get("sid") for row in rtc))
    config = read_env(renderer_env(root))
    host = host_status(config, state)
    requested = config.get("LIVEKIT_VIDEO_ENCODER", "NVENC_REQUIRED")
    native_state = state.get("native", {})
    native_policy = (native_state.get("policyAbi") == 1 and native_state.get("simulcastAbi") == 2 and
                     native_state.get("exact480Contract") == 1 and native_state.get("pipelineMetricsAbi") == 1 and
                     expected_hash == actual_hash)
    if software:
        native_policy = native_policy and native_state.get("softwareSimulcastAbi") == 1 and \
            native_state.get("encoderPolicy") == "SOFTWARE"
    expected_encoder = "SOFTWARE" if software else "NVENC_REQUIRED"
    operational = bool(len(processes) == 1 and native_ok and native_policy and not duplicate and rendering_ok and
                       connected and published and capture > 0 and submission > 0 and requested == expected_encoder)
    operational = operational and host["displayVerified"]
    high = any(row.get("width") == "1920" and row.get("height") == "1080" for row in encoded)
    failed = bool(duplicate or wrong_encoder or len(processes) > 1 or len(maps) > 1 or
                  any("EncoderRequirementFailure" in line for line in lines[-100:]))
    verified = layer_status["threeLayersVerified"]
    result = {"utc": utc(), "status": "failed" if failed else "healthy" if operational and verified
              else "pending-media" if operational else "not-ready", "processes": processes,
              "gpuName": gpu_name or "unverified", "gpuRenderingVerified": bool(gpu_ok),
              "runtimeVariant": "CPU" if software else "GPU",
              "packageRuntimeVariant": PROFILE.get("runtimeVariant", "GPU"),
              "deviceSelectionPolicy": config.get("BOM_RENDERER_DEVICE", "explicit package"),
              "softwareRenderingVerified": bool(software and rendering_ok),
              "hostCurrent": host,
              "display": state.get("display", {}), "displayEvidence": "setup attestation; runtime GPU from Player.log",
              "ffiPath": intended, "ffiSha256": actual_hash, "nativeHashMatchesSetup": expected_hash == actual_hash,
              "loadedFfiPaths": maps, "exactlyOneIntendedFfiLoaded": native_ok, "duplicates": duplicate,
              "nativePolicyAbi": state.get("native", {}).get("policyAbi"), "nativePolicyAttested": native_policy,
              "liveKitConnected": connected, "videoPublished": published, "requestedEncoder": requested,
              "hardwareEncodingVerified": hardware, "high1080EncodedVerified": high,
              "performance": perf, "outboundLayers": rtc, "frontendReceptionVerified": False,
              "simulcast": layer_status,
              "performance60FpsAcceptanceVerified": False,
              "recentErrors": [redact(line) for line in lines[-250:] if
                               re.search(r"exception|failed|error|unavailable", line, re.I)][-12:]}
    from deploy_common import renderer_id
    result["rendererId"] = renderer_id(config)
    result["publisherIdentity"] = "unity-bom-arena-live" + ("-" + result["rendererId"] if result["rendererId"] else "")
    roles = re.findall(r"(?:Renderer role=|Snapshot renderer=)(YOU|OTHER)", "\n".join(lines))
    result["rendererRole"] = roles[-1] if roles else "UNOBSERVED"
    result["failoverValidation"] = "PENDING_VM_VALIDATION"
    result["activeReleaseVersion"] = read_json(root / "build-manifest.json", {}).get("buildId")
    result["nativeSimulcastAbi"] = native_state.get("simulcastAbi")
    result["exact480Contract"] = native_state.get("exact480Contract")
    result["graphicsBackend"] = graphics.get("type") or graphics.get("api") or "unverified"
    result["driverEvidence"] = state.get("gpu", {}).get("devices", [])
    result["validationStates"] = {
        "CONFIGURED":bool(state), "NATIVE_PREFLIGHT_PASSED":bool(native_policy and native_ok),
        "RENDERER_STARTED":len(processes) == 1,
        "PUBLISHER_HEALTHY":bool(operational and high and (verified if software else hardware)),
        "PENDING_MEDIA_VALIDATION":not verified,
        "THREE_LAYERS_VERIFIED":verified, "FRONTEND_VERIFIED":False}
    return result


def wait_healthy(root, seconds=120):
    deadline = time.monotonic() + seconds
    last = {}
    while time.monotonic() < deadline:
        last = status(root)
        if last["status"] in {"healthy", "failed"}:
            return last
        time.sleep(5)
    return last
