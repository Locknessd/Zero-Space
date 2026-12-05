"""Run on the private Ubuntu22.04 native build host; no publish, driver install or Unity startup."""
import argparse
import json
from pathlib import Path
import subprocess
import sys
sys.path.insert(0, str(Path(__file__).resolve().parent))
from release_common import ROOT, sha, write


def probe(script, plugin, *options):
    raw = subprocess.check_output([sys.executable, ROOT / "Tools/BomRenderer/Native" / script,
                                   "--plugin", plugin, *options], text=True)
    return json.loads(raw.strip().splitlines()[-1])


if __name__ == "__main__":
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--plugin", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--mode", choices=["NVENC", "SOFTWARE"], default="NVENC")
    p.add_argument("--compiled-only", action="store_true",
                   help="Private Linux build without GPU: verify real ABI/compiled capability only; VM session checks remain required.")
    a = p.parse_args()
    if sys.platform != "linux":
        p.error("Actual ABI and session attestation requires the Linux NVIDIA build host.")
    abi = probe("verify-plugin-abi.py", a.plugin, "--max-glibc", "2.35")
    layers = probe("verify-simulcast-plugin.py", a.plugin)
    software = probe("verify-software-plugin.py", a.plugin)
    nvenc = probe("verify-nvenc-plugin.py", a.plugin,
                  *( ["--compiled-only", "--allow-unavailable"] if a.mode == "SOFTWARE" else
                     ["--compiled-only"] if a.compiled_only else ["--sessions", "3"] ))
    report = {"sha256":sha(a.plugin), "policyAbi":nvenc["policyAbi"], "simulcastAbi":layers["simulcastAbi"],
              "exact480Contract":layers["exact480Contract"], "nvencCompiled":nvenc["nvencCompiled"],
              "sessionsOpened":nvenc["simultaneousH264CapableSessionsOpened"],
              "hardwareSessionsVerified":not a.compiled_only and a.mode == "NVENC",
              "encoderPolicy":"SOFTWARE" if a.mode == "SOFTWARE" else "NVENC_REQUIRED",
              "softwareSimulcastAbi":software.get("softwareSimulcastAbi",0),
              "abi":{k:abi[k] for k in ["eagerLoadVerified", "hostGlibc", "requiredGlibcVersions"]},
              "runtimeLayersVerified":False, "frontendVerified":False}
    write(a.out, report)
    print("Native compiled/ABI attestation recorded. Actual encoding/layers/FPS remain PENDING_VM_VALIDATION.")
