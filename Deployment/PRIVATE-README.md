# BOM Renderer — PRIVATE token-authenticated deployment

This repository and its release assets must remain PRIVATE. It contains deployment entry files and compiled
runtime releases; Unity/native implementation source and Unity Git history are not distributed here.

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

Ubuntu22.04/24.04 x86_64 with a compatible provider-installed NVIDIA driver, graphics/display and NVENC access.
The installer does not install/replace NVIDIA drivers. It performs safe bounded APT locking, userspace dependency
installation, NVIDIA/X11/XAUTHORITY/audio setup, FFI ABI2/session checks, supervision, startup and publisher health.
Systemd is enabled for boot where available. Detached supervision survives SSH disconnect on containers;
container reboot recovery still needs the provider's startup hook.

H264 NVENC_REQUIRED; target1080p60/6500kbps,720p60/2500kbps,480p60/1000kbps under congestion control.
Room bom-arena-live, identity unity-bom-arena-live, track battle-camera/audio battle-audio are preserved.
No silent software, ABI1,360p or single-layer fallback. ABI/export checks and session probes are not actual
WebRTC three-layer or frontend60FPS acceptance. Candidate releases remain PENDING_VM_VALIDATION.

The unchanged v2026.11.23.4 ZIP uses the legacy manifest kind public-runtime to identify the compiled/prebuilt
package policy. This label does not grant public GitHub access: repository privacy and API authentication are
enforced independently before any download. All runtime bytes and the archive SHA256 are retained.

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
# Hot standby

Use a different stable `--renderer-id gpu1` / `--renderer-id gpu2` on each VPS.
IDs accept 1–32 ASCII letters, digits, `_`, `-`; empty retains legacy single-renderer behavior.
Existing IDs are preserved on redeployment; conflicting IDs are rejected.
Both renderers publish to the same room with different participant identities.
BE controls YOU/OTHER; only YOU sends animation signals. No Unity-side election.
Role, identity, and each video layer appear in `check-status.sh` output.
Actual two-VPS promotion, media continuity and future-milestone emission remain PENDING_VM_VALIDATION.
