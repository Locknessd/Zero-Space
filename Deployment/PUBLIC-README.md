# BOM Arena — Linux renderer deployment

Public releases contain the compiled Linux x86_64 graphical Player and its required deployment,
native verification and performance tools. Unity development source, native implementation source,
Git metadata, real renderer.env files and credentials are excluded.

## Installation

Use a compatible NVIDIA Ubuntu22.04/24.04 x86_64 VPS with a provider-installed working driver,
graphics/display passthrough and NVENC capability. Root or passwordless sudo and outbound HTTPS are required.
The installer does not install or replace NVIDIA drivers. No GitHub login, Unity Editor, source clone,
WinSCP upload or manual native build is required on the VPS.

Copy the exact verified Bash command generated for the release. It pins the public bootstrap commit,
bootstrap SHA256, release version and archive SHA256. It verifies bootstrap before executing it;
do not substitute an unchecked mutable curl-pipe-bash command.

The same command downloads and validates the archive and every runtime file, checks OS/GPU/native ABI,
installs dependencies, discovers a usable NVIDIA X11 display or provisions an authenticated display,
configures audio and supervision, starts Unity and checks publisher health.
APT lock acquisition waits up to900 seconds. Active locks are never deleted and unattended-upgrades is not killed.
Pending dpkg/kernel/DKMS errors stop installation for provider/operator repair rather than changing drivers.

For a new host, the installer securely prompts for the actual renderer credential without echoing it.
Existing private env, display and audio settings are retained on redeploy. No LiveKit API secret belongs
in the Player or renderer configuration. Publisher URL/JWT are obtained from the configured backend.
Stop the previous host's publisher before confirming handover; a local process lock cannot coordinate two VPSs.

## Streaming contract

- Unity graphical OpenGLCore on NVIDIA; persistent renderer across sequential matches.
- H264 with NVENC_REQUIRED; native policyABI1, simulcastABI2, exact480 contract1, metricsABI1.
- High:1920x1080, target60FPS, target6500kbps.
- Medium:1280x720, target60FPS, initial2500kbps.
- Low:854x480, target60FPS, initial1000kbps.
- Room bom-arena-live; identity unity-bom-arena-live; video battle-camera; audio battle-audio.

Targets remain subject to congestion control, subscriber demand and actual hardware capability.
Software, ABI1,360p and single-layer fallback are not silently substituted.
Successful compilation, exported symbols or an NVENC session probe do not prove actual WebRTC hardware encoding.
Candidates remain PENDING_VM_VALIDATION until actual three-RID encoding and frontend playback are measured.

## Operations

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/stop-game.sh
sudo bash /workspace/bom-renderer/restart-game.sh
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py \
  --renderer-dir /workspace/bom-renderer --seconds 60 --out /workspace/bom-renderer.shared/logs/perf-60s
```

The stable /workspace/bom-renderer path points to a complete versioned release in .releases.
Private configuration, service state and persistent logs live in .shared; verified downloads use .downloads.
Native backups stay outside Unity-scanned plugin directories. Failed managed activation restores the prior release.
No old release, configuration or existing remote repository is automatically deleted.

Systemd is used where available; otherwise a detached supervisor keeps the renderer alive after SSH disconnect.
Provider containers still require their provider startup hook for reboot recovery.

Status distinguishes native preflight, renderer startup, publisher health, pending media, three-layer verification
and frontend verification. Acceptance requires actual distinct negotiated RIDs, encoded dimensions and frame
counter deltas for1920x1080/1280x720/854x480, NVIDIA H264 encoder/backend and hardware=true in one session.
Exercise all three qualities to account for dynacast. Measure renderer/capture/conversion/FFI/encoded/outbound
and browser decoded/rendered FPS separately at matching UTC times. No stable60FPS claim is made without those data.
