"""Inspect actual ELF exports locally. Compiled symbols alone never establish NVENC runtime success."""
from pathlib import Path
import struct
from release_common import read, sha

REQUIRED = ["livekit_ffi_initialize", "livekit_ffi_request", "livekit_ffi_drop_handle",
            "livekit_bom_encoder_policy_v1", "livekit_bom_simulcast_v2",
            "livekit_bom_simulcast_480_contract_v1", "livekit_bom_nvenc_v1",
            "livekit_bom_nvenc_sessions_v1", "livekit_bom_nvenc_failures_v1",
            "livekit_bom_pipeline_metrics_v1", "livekit_bom_pipeline_counter_v1"]


def exports(path):
    data = Path(path).read_bytes()
    if len(data) < 64 or data[:6] != b"\x7fELF\x02\x01" or struct.unpack_from("<H", data, 18)[0] != 62:
        raise ValueError("Native FFI must be little-endian ELF64 x86_64.")
    offset = struct.unpack_from("<Q", data, 40)[0]
    stride, count = struct.unpack_from("<HH", data, 58)
    if stride < 64 or offset + stride * count > len(data):
        raise ValueError("Invalid ELF section table.")
    sections = [struct.unpack_from("<IIQQQQIIQQ", data, offset + i * stride) for i in range(count)]
    names = set()
    for section in sections:
        if section[1] != 11:
            continue
        strings = sections[section[6]]
        table = data[strings[4]:strings[4] + strings[5]]
        if section[9] < 24:
            raise ValueError("Invalid dynamic symbols.")
        for start in range(section[4], section[4] + section[5], section[9]):
            name, _, _, defined, _, _ = struct.unpack_from("<IBBHQQ", data, start)
            end = table.find(b"\0", name)
            if defined and end > name:
                names.add(table[name:end].decode("utf-8", "replace"))
    return names


def inspect(path, attestation=None, software=False, automatic=False):
    if software and automatic:
        raise ValueError("AUTO requires both NVENC and software capabilities, not a SOFTWARE-only artifact.")
    required = REQUIRED + (["livekit_bom_software_simulcast_v1"] if software or automatic else [])
    missing = sorted(set(required) - exports(path))
    report = read(attestation) if attestation and Path(attestation).is_file() else {}
    abi = report.get("abi", report.get("abiProbe", {}))
    verified = (not missing and report.get("sha256") == sha(path) and abi.get("eagerLoadVerified") is True
                and report.get("policyAbi") == 1 and report.get("simulcastAbi") == 2
                and report.get("exact480Contract") == 1
                and (report.get("softwareSimulcastAbi") == 1 and report.get("encoderPolicy") == "SOFTWARE"
                     if software else report.get("nvencCompiled") is True)
                and abi.get("hostGlibc") == "2.35")
    if automatic:
        verified = verified and report.get("encoderPolicy") == "NVENC_REQUIRED" and (
            report.get("softwareSimulcastAbi") == 1) and (
            report.get("cpuOnlyHostEagerLoadVerified") is True)
    return {"sha256":sha(path), "missingExports":missing, "architecture":"ELF64 x86_64",
            "status":"NATIVE_ARTIFACT_ATTESTED" if verified else "BLOCKED_NATIVE_DISTRIBUTION",
            "glibcBaselineRequired":"2.35", "attestationMatches":verified,
            "policyAbi":report.get("policyAbi"), "simulcastAbi":report.get("simulcastAbi"),
            "exact480Contract":report.get("exact480Contract"), "nvencCompiled":report.get("nvencCompiled",False),
            "encoderPolicy":"AUTO_DEVICE" if automatic else "SOFTWARE" if software else "NVENC_REQUIRED",
            "cpuOnlyHostEagerLoadVerified":report.get("cpuOnlyHostEagerLoadVerified",False),
            "softwareSimulcastAbi":report.get("softwareSimulcastAbi",0),
            "hardwareSessionsVerified":report.get("hardwareSessionsVerified",False),
            "runtimeLayersVerified":False, "frontendVerified":False,
            "remainingRequirement":(("Actual CPU VM OpenH264 frames, all three RIDs and frontend FPS." if software else
                "Actual NVIDIA VM sessions, WebRTC hardware frames, all three RIDs and frontend FPS.")
                if verified else "Supply a compatible pinned FFI and matching Linux ABI/encoder-policy report. "
                "Private native source is not approved for runtime distribution.")}
