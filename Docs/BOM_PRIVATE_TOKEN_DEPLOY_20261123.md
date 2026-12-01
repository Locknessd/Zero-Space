# BOM PRIVATE release/token deployment — 2026-11-23

Both s0nkate/bom-renderer-source and s0nkate/bom-renderer-deploy must remain PRIVATE.
Publication rechecks both identities/privacy before mutations and each runtime asset upload.
No additional Unity source/history migration, repository deletion, driver replacement or Unity rebuild is performed.

The unchanged v2026.11.23.4 runtime ZIP is262404339bytes, SHA256
42919adfbf4ef8f1e424050d7dd2558307d76b989981e728c13c0012aeb50cdd.
Native FFI SHA256 is0791abb048dc9b56d9b6e02fc8a875452a1cf9e772140dc52b5d950e6bcfd9db.
It passed actual Ubuntu22.04/glibc2.35 ELF/export/eager-load/ABI2/exact480 and compiled-NVENC checks in private CI.
No NVIDIA GPU/session/WebRTC-layer/frontend runtime success is inferred from that build.

The private deployment Git history contains only bootstrap.sh, README.md and release-channel.json.
The four release assets are compiled ZIP, SHA256SUMS, build-manifest.json and release-notes.md.
The retained archive has legacy schema label public-runtime, identifying prebuilt/no-source policy only;
it does not make the repository/assets public. A private API identity check precedes downloads.

## VPS token

Create a fine-grained PAT owned by s0nkate, restricted to bom-renderer-deploy only:
Contents Read-only and automatic Metadata Read-only. Grant no write/admin/workflow or native-source-repo access.
The publishing workstation uses its existing authenticated GitHub CLI separately; do not use that credential on the VPS.
The operator must select the token restrictions: read-only API calls cannot introspect every permission granted to a PAT.

The generated one-line PuTTY command prompts invisibly. It uses anonymous pipes/file descriptors rather than
credential files, environment or process arguments. Bootstrap download is a pinned authenticated Contents API request
without redirect following. Downloaded bytes must match the independently trusted bootstrap SHA256 before execution.
Private release metadata and binary assets are fetched with GET via REST. Asset redirect requests are rebuilt without
Authorization or cookies; non-HTTPS/unapproved CDN hosts are refused. Token references/descriptors are cleared before
an exec into setup, so services never inherit the download credential. No signed redirect URL or token is logged.

No GitHub CLI/source clone/WinSCP/manual upload/Unity Editor/native compilation is required on the VPS.
Use the final `putty-command.txt` under D:/BOMRendererDeploy/releases/v2026.11.23.4 after publication verification.
The one command installs missing runtime tools with safe APT waiting, configures GPU/X11/audio, validates native,
enables systemd boot supervision where available and starts/checks the persistent renderer. Container supervision
survives SSH disconnect, while provider startup hooks are still needed for container reboot recovery.

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
sudo tail -F /workspace/bom-renderer/logs/Player.log
```

The H264 NVENC_REQUIRED/ABI2 profile remains1080p60@6500,720p60@2500,480p60@1000kbps under congestion control.
Room, identity, tracks, gameplay, shaders, VFX, HUD, camera, Socket.IO and audio are unchanged.
Actual three negotiated RIDs, resolutions/counter deltas, NVIDIA encoder/backend, synchronized audio/video and frontend
decoded FPS require acceptance on a compatible NVIDIA VPS. Release is a candidate/PENDING_VM_VALIDATION.
