# Audit / release notes — 2026-11-23

Source baseline: `Logs/DeployUpgrade-20261123/source-before`. Existing uncommitted VFX/capture work was retained.
No SSH production target was supplied or contacted. No VM service, driver, credential or deployed plugin changed.

## Confirmed from source

- Previous root setup created `bom-native-before-*` directories under `_Data/Plugins`. Unity scans native plugins
  recursively. New `Native/install-native-plugin.sh` places backups outside the entire Player; deployment also
  quarantines recognized legacy backups and refuses unknown copies. Runtime verifies `/proc/<pid>/maps` paths.
- Previous custom build copied only selected scripts and a native README. Ordinary Linux builds had no complete
  tooling ZIP/manifest and the scene token scrubber applied only to the custom menu. Linux postprocessing now
  packages all project tools automatically, fails for missing/private files and hashes the immutable release.
  The scene scrubber runs on every Linux build copy, without saving source scenes.
- Existing high profile and launcher defaulted to 4500 kbps. New high1080 default is 6500 kbps; explicit env
  overrides remain authoritative. Native encoder preset, WebRTC congestion control and degradation behavior
  were not changed. No claim that bitrate alone fixes blurry FE video.
- `BomRendererQuality.cs` uses MSAA4, anisotropic filtering, full mip quality and high render scale1.15.
  Its adaptive floor is1.0, so it does not deliberately render high profile below native1080.
  BattleScene camera has dynamic resolution disabled, postprocessing enabled, antialiasing mode0 (no FXAA/TAA).
  These graphics/VFX settings were preserved to avoid an unmeasured quality/FPS regression.
- `LiveKitPublisher.Video.cs` captures the final Game View/HUD into persistent textures, then letterboxes/copies
  into the configured output. `LiveKitFrameSource.cs` keeps the bounded async readback ring. It remains
  GPU→CPU RGBA readback plus CPU native I420 conversion; no zero-copy claim.
- Cached pinned native source uses NVIDIA P4/ultra-low-latency, CBR, frameIntervalP1 and WebRTC-requested keyframes.
  This task does not change the encoder factory or shader/capture threading. The native ABI/session/policy probes
  remain mandatory and stock bootstrap FFI is never labelled NVENC-ready.

## Implemented deployment path

Editor `BomVpsDeployWindow*.cs` → self-contained .NET10 SSH.NET2026 worker → SFTP archive staging/SHA256 →
Linux `deploy_release.py` → manifest/setup/native/X11/audio → exact old process stop → atomic stable symlink →
systemd or detached supervisor → recent Player/FFI/WebRTC health evidence → rollback on required failure.

The Windows worker is isolated from Player assemblies and native packages. Private key/passphrase stay local;
only explicit runtime config is uploaded mode0600. First/changed host keys require UI review; RSA SHA-1 is excluded.
No production credentials are packaged. Non-root users require passwordless sudo and real device access.
Legacy unknown supervisors require explicit migration handling instead of broad kill/restart guesses.

New setup reuses a compatible plugin after actual probes, installs compilers/CUDA only if a rebuild is needed,
checks signed APT plans against driver changes, preserves working X11/Pulse/PipeWire and IME settings,
and creates scoped private display/audio resources only when necessary. A compiled encoder with unavailable
hardware sessions stops with a provider/session-capacity blocker, not an unnecessary rebuild/software fallback.

## Hypotheses requiring VM + FE measurements

- FE may subscribe/decode720p, upscale with CSS/device pixel ratio, use a blur filter or be bandwidth limited.
  No FE source was available; browser helper now records decoded dimensions/FPS, CSS sizes/scaling/filter/transform.
- 4.5 Mbps may be insufficient for the scene's moving fine detail at1080p60. Compare same combat at6/6.5/8 Mbps
  with actual high RID bitrate, quality limitation, loss, RTT and browser decode resolution.
- Per-layer pausing/dynacast may suppress high layer until a subscriber requests it. Three configured layers do
  not establish three active encoded RIDs. Status distinguishes setup/session evidence from real outbound media.
- Stable average FPS does not exclude frame-time spikes or browser freezes. Compare VFX markers, p95/p99,
  render/capture/submission/encode/received/decoded/callback FPS over the same UTC window.

## Validation scope

Local tests exercise actual C#/Unity compilation and Linux packaging, Python3.10 logic, native transaction
failure fixtures, key parsing/authentication/host trust and SFTP on localhost with synthetic remote command handling.
They do not validate Ubuntu apt installation, NVIDIA Xorg, CUDA compilation/session availability, reboot behavior,
real LiveKit publication, audio playback, actual 60 FPS or before/after FE sharpness on this release.

Final local test/build results and artifact hashes are recorded under `Logs/DeployUpgrade-20261123`.
VM acceptance procedure, runtime commands and rollback are in [BOM_ONE_CLICK_DEPLOY.md](BOM_ONE_CLICK_DEPLOY.md).
