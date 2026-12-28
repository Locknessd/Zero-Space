# BOM Renderer — PRIVATE token-authenticated deployment

This repository and its release assets must remain PRIVATE. It contains deployment entry files and compiled
runtime releases; Unity/native implementation source and Unity Git history are not distributed here.

## Choose the operating system

| Environment | Download / deployment guide | Encoding |
|---|---|---|
| Linux x86_64 VPS | [Linux folder](https://github.com/s0nkate/bom-renderer-deploy/tree/main/Linux) | AUTO: NVIDIA NVENC or explicit CPU software mode |
| Windows x86_64 desktop/VPS | [Windows folder](https://github.com/s0nkate/bom-renderer-deploy/tree/main/Windows) | Direct3D11 rendering, OpenH264 software encoding |

The platform folders contain guides, checksums and manifests; the complete compiled ZIPs are private Release
assets. Do not deploy the GitHub source-code ZIP. Use unique renderer IDs if both platforms run concurrently.

Use the new [single AUTO package and deployment guide](DEPLOY-AUTO.md) for NVIDIA and CPU-only VPS hosts.
Earlier explicit [GPU](DEPLOY-GPU.md) / [CPU](DEPLOY-CPU.md) candidates remain available for rollback.

## VPS token

Create a fine-grained personal access token on GitHub with resource owner s0nkate:

- Repository access: Only select repositories → bom-renderer-deploy only.
- Repository permission: Contents → Read-only.
- Metadata → Read-only (automatically required).
- No write, admin, Actions/workflow or private source repository access.

Choose an appropriate expiration. The downloader only makes GET requests to this repository's REST API;
GitHub does not provide token permission introspection here, so select the restricted permissions when creating it.
Never reuse the workstation's publishing credential as the VPS token.

## One command

Use the exact command in the release handover. It pins bootstrap commit/SHA256 and release/archive SHA256.
It prompts for the token without echo. The token is not entered in command history, arguments, environment,
files, logs, manifests or systemd. Anonymous pipes pass it to the verified bootstrap. It is discarded before setup.
Do not paste the token into chat or modify the command to include it.

Bootstrap is read through GitHub's Contents REST API; private release assets are downloaded through the release
asset REST API with application/octet-stream. No browser_download_url or anonymous raw URL is assumed to work.
Asset redirects receive a newly constructed anonymous request. Authorization never leaves the fixed repository
API origin; unexpected hosts or non-HTTPS redirects are refused. Signed redirect URLs are not logged.

No GitHub CLI, Unity Editor, private source clone, manual ZIP upload or native compilation is required on the VPS.
The first run securely prompts separately for the actual backend renderer credential and stable renderer ID.
Only legacy mode without an ID requires the previous single publisher to be stopped and handover confirmed.
Existing private runtime configuration is preserved on redeployment. GitHub credentials are not persisted.

## Runtime

The AUTO package supports Ubuntu22.04/24.04 x86_64 and selects the device during setup:

- **GPU:** NVIDIA graphics and H.264 NVENC_REQUIRED. No silent OpenH264 fallback.
- **CPU:** Mesa llvmpipe on authenticated Xvfb and explicit OpenH264 software encoding. No NVIDIA/CUDA required.

One Unity graphical Player and one dual-mode prebuilt FFI serve both modes. Set BOM_RENDERER_DEVICE=AUTO.
Exposed NVIDIA with a broken driver/GL/NVENC fails visibly; no silent CPU downgrade.
The selected GPU/CPU mode is persisted and validated on restart, never switched during a match/reconnect.
Re-run setup while stopped when moving the same package to a different type of host.
Targets are 1080p/720p/480p at 60 FPS and 6500/2500/1000 kbps under congestion control.
CPU target FPS is not a throughput guarantee. Both variants remain PENDING_VM_VALIDATION until measured.

GPU requires a compatible provider-installed NVIDIA driver, graphics/display and NVENC access.
The installer does not install/replace NVIDIA drivers. It performs safe bounded APT locking, userspace dependency
installation, NVIDIA/X11/XAUTHORITY/audio setup, FFI ABI2/session checks, supervision, startup and publisher health.
CPU setup provisions Mesa/Xvfb and validates the prebuilt SOFTWARE FFI without NVENC session probes.
Systemd is enabled for boot where available. Detached supervision survives SSH disconnect on containers;
container reboot recovery still needs the provider's startup hook.

H264 NVENC_REQUIRED; target1080p60/6500kbps,720p60/2500kbps,480p60/1000kbps under congestion control.
The CPU release explicitly replaces NVENC_REQUIRED with SOFTWARE and hardware-rendering requirements with llvmpipe checks.
Room bom-arena-live, identity unity-bom-arena-live, track battle-camera/audio battle-audio are preserved.
No implicit software fallback in the GPU release, ABI1,360p or single-layer fallback. ABI/export checks and session probes are not actual
WebRTC three-layer or frontend60FPS acceptance. Candidate releases remain PENDING_VM_VALIDATION.

The manifest kind public-runtime is a legacy label for the compiled/prebuilt package policy. It does not grant
public GitHub access: repository privacy and API authentication are enforced independently before any download.
Each new GPU/CPU release has its own archive, native FFI and SHA256; use the matching release guide.

## Operations and rollback

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
sudo tail -F /workspace/bom-renderer/logs/Player.log
```

The stable renderer path points to a versioned .releases directory. Private env, service state and persistent
logs use .shared; hashed downloads use .downloads. Failed managed activation restores the prior release.
Previous releases/configuration are not deleted. Different renderer IDs may publish concurrently.
Stop the previous host before confirming handover in legacy mode, or before moving the same ID to another host.
Actual NVIDIA rendering, NVENC encoder/backend, three negotiated RIDs and encoded dimensions/counters,
audio and frontend decoded FPS still require validation on the target VPS.
CPU acceptance instead requires llvmpipe rendering, OpenH264/EncoderBackendSoftware, hardwareEncoding=false,
and all three negotiated RID dimensions with positive encoded/sent counters in the same stats batch.
Never interpret CPU health as NVIDIA hardware validation. Both require browser decoded/rendered FPS measurements.
# Hot standby

Use a different stable `--renderer-id gpu1` / `--renderer-id gpu2` on each VPS.
IDs accept 1–32 ASCII letters, digits, `_`, `-`; empty retains legacy single-renderer behavior.
Existing IDs are preserved on redeployment; conflicting IDs are rejected.
Both renderers publish to the same room with different participant identities.
BE controls YOU/OTHER; only YOU sends animation signals. No Unity-side election.
Role, identity, and each video layer appear in `check-status.sh` output.
Actual two-VPS promotion, media continuity and future-milestone emission remain PENDING_VM_VALIDATION.
