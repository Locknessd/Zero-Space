# BOM deploy implementation plan — 2026-11-23

1. Preserve the existing uncommitted implementation; audit capture, bitrate, layers, build and native scripts.
2. Add complete automatic Linux packaging, immutable file hashes, native symbol facts and runtime attestations.
3. Move native backups outside all Player/plugin paths; add idempotent dependency/GPU/X11/native setup.
4. Add safe start/stop/restart/status, persistent supervision, staging activation and rollback.
5. Add an Editor-only SSH/SFTP client with host-key trust, encrypted-key support and sanitized progress.
6. Verify local unit/integration/script/Unity build checks and package all runtime tools.

Production is untouched until explicit authorization. Hardware probes, X11, LiveKit media and visual quality
must be verified on the actual VM. A process start or an NVENC session probe is not final media success.
The source baseline is in `Logs/DeployUpgrade-20261123/source-before`.
