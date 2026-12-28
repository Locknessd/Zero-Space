"""Explicit proposed public allowlist. No recursive copy of private Unity/tool sources."""
from pathlib import Path, PurePosixPath

ROOT_FILES = ["setup-vps.sh", "run-renderer.sh", "run-game.sh", "stop-game.sh", "restart-game.sh",
              "check-status.sh", "start.sh", "load-renderer-env.sh", "renderer.env.example",
              "verify-vm-nvenc.sh", "verify-build-host.py", "verify-vm-drivers.py", "renderer-flavor"]
VERIFY_FILES = ["bom_native_common.py", "verify-plugin-abi.py", "verify-nvenc-plugin.py",
                "verify-simulcast-plugin.py", "verify-software-plugin.py"]
DEPLOY_MODULES = ["deploy_apt", "deploy_audio", "deploy_boot_resources", "deploy_cli", "deploy_common", "deploy_dependencies",
                 "deploy_display", "deploy_download", "deploy_download_state", "deploy_gpu", "deploy_cpu", "deploy_auto", "deploy_health", "deploy_host_status",
                 "deploy_layers", "deploy_manifest", "deploy_native", "deploy_preflight", "deploy_process",
                 "deploy_profile", "deploy_release", "deploy_services", "deploy_setup", "deploy_supervisor"]
PERF_FILES = ["collect-vfx-performance.py", "summarize-vfx-performance.py", "fe-inbound-diagnostics.js",
              "capture-vm-metrics.sh", "inspect-renderer-gpu.sh"]
PLUGIN_NAMES = {"liblivekit_ffi.so", "libAppUINativePlugin.so", "lib_burst_generated.so"}
PLAYER_ROOT_FILES = {"BomRenderer.x86_64", "UnityPlayer.so", "libdecor-0.so.0", "libdecor-cairo.so"}
REPOSITORY_FILES = ["bootstrap.sh", "README.md", "release-channel.json", "DEPLOY-GPU.md", "DEPLOY-CPU.md", "DEPLOY-AUTO.md"]
PRIVATE_SUFFIXES = {".cs", ".cpp", ".h", ".rs", ".inc", ".ppk", ".pem", ".key", ".env",
                    ".debug", ".pdb", ".mdb", ".anim", ".prefab", ".unity", ".tar", ".gz",
                    ".exe", ".bat", ".cmd", ".pfx", ".meta", ".shader", ".compute", ".cginc",
                    ".hlsl", ".glsl", ".c", ".hpp", ".csproj", ".ps1", ".zip", ".7z", ".rar", ".unitypackage"}


def tool_paths():
    return (["Tools/BomRenderer/Deployment/"+name+".py" for name in DEPLOY_MODULES] +
            ["Tools/BomRenderer/Native/"+name for name in VERIFY_FILES] +
            ["Tools/BomRenderer/"+name for name in PERF_FILES] + ["Tools/BomRenderer/stream-profile.json"])


def allowed(name):
    p = PurePosixPath(name)
    if p.is_absolute() or ".." in p.parts or "\\" in name:
        return False
    if p.suffix.lower() in PRIVATE_SUFFIXES or p.name in {"renderer.env", "BomRenderer.local.json"}:
        return False
    if name in ROOT_FILES + tool_paths() + ["README-DEPLOY.md", "build-manifest.json"]:
        return True
    if name in PLAYER_ROOT_FILES:
        return True
    if name.startswith("BomRenderer_Data/Plugins/"):
        return len(p.parts) == 3 and p.name in PLUGIN_NAMES
    if name.startswith(("BomRenderer_Data/", "MonoBleedingEdge/")):
        return not any(x in p.parts for x in {"Sources", "Source", "Tests", ".git", "Symbols"})
    return False


def description():
    return {"schema":1, "approval":"PROPOSED_OWNER_APPROVAL_REQUIRED", "publicRepositoryFiles":
            REPOSITORY_FILES, "runtimeRootFiles":ROOT_FILES,
            "publicDeploymentPython":tool_paths(), "compiledRuntimeRoots":["BomRenderer_Data", "MonoBleedingEdge"],
            "compiledPlayerRootFiles":sorted(PLAYER_ROOT_FILES),
            "plugins":sorted(PLUGIN_NAMES), "privateSourceExcluded":True,
            "nativeSourceIncluded":False, "compiledRuntimeReverseEngineeringRisk":True,
            "compiledAndThirdPartyRedistributionApprovalRequired":True}
