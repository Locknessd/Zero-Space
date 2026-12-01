# BOM private source / public runtime — Phase B

SUPERSEDED: the owner stopped full Unity source/history migration on2026-11-23.
Use [runtime-only deployment](BOM_RUNTIME_ONLY_RELEASE_20261123.md). The source-push instructions below
describe the previous scope and must not be resumed. Existing remote data is retained pending owner instructions.

Private source: https://github.com/s0nkate/bom-renderer-source

Public deployment: https://github.com/s0nkate/bom-renderer-deploy

Source branch: `feat/vast-vm-nvenc-h264-simulcast`. Public deployment branch: `main`.
The original `origin` is preserved. Private upload uses the separate `bom-source` remote without force.
Git history is retained. Large historical uploads advance ancestor checkpoints to respect GitHub's per-push limit.
The isolated `ci/native-ffi-*` branch contains only approved native build inputs, to run the private Linux build
while the complete Unity history uploads. It does not replace the full source branch or publish source publicly.

## Local implementation and build

Unity6000.4.0f1 built the actual Linux x86_64 graphical Player:
`Builds/BomRenderer-Linux-Release-v2026.11.23.1`.
Public staging is separate: `Builds/Releases/v2026.11.23.1`.
The original Player/tools ZIPs remain unchanged; generated public packages never include private native source,
gameplay C# source, Editor SSH tools, real renderer.env, local settings or keys.

Production profile: H264, NVENC_REQUIRED, native policy1, simulcastABI2, exact480 contract1, pipeline metrics1.
Targets:1920x1080@60/6500kbps,1280x720@60/2500kbps,854x480@60/1000kbps.
WebRTC congestion control is preserved. No software or single-layer fallback is introduced.

Source/head security audit includes tracked and nonignored untracked text plus30 relevant historical commits.
Synthetic test credentials are explicitly classified by exact value and test path; arbitrary test credentials
remain findings. The two flagged historical JWTs were local-test tokens expired2026-11-05. Scene credentials are
empty now, without rewriting history or changing asset GUIDs. No claim is made that all Git history is clean.
Fresh source state is checked against the reviewed audit before committing/pushing.

## Native build and verification

The currently local FFI SHA256 is
`b0e3b91dcf42b486045b6acca4863b132e3c4d114d5701b5759c7661c04ea1eb`.
It is a bootstrap library, missing required BOM exports. Packages containing it are
`BLOCKED_NATIVE_DISTRIBUTION`; they cannot be published as deployable candidates.

The manually dispatched private Actions workflow uses pinned action commits and an actual Ubuntu22.04/CUDA12.8
build container, Clang21 and Rust1.97.1. It builds bundled pinned LiveKit source and verifies ELF, dependency ABI,
glibc2.35, BOM policy, ABI2, exact480 and compiled NVENC capability. It does not install host NVIDIA drivers,
access the production VPS or start Unity. Its artifact and provenance remain private.

GPU-less CI records `hardwareSessionsVerified=false`; it cannot prove NVENC sessions, actual WebRTC NVIDIA
encoding, three active RIDs, frame rates or frontend decode. Those remain `PENDING_VM_VALIDATION`.
On the target VM, all native/hardware preflight checks must succeed before managed activation/startup.

## Public publication gate

No compiled runtime is public until explicit owner approval covers the Player, bundled assets, native libraries
and third-party dependencies, and an actual compatible native artifact has passed the required checks.
Only bootstrap.sh, README.md and release-channel.json may enter the isolated public Git history.
The ZIP is a versioned Release asset, not a normal Git blob. Private Git history never enters that checkout.

Release candidates remain prereleases/PENDING_VM_VALIDATION; stable promotion requires reviewed three-RID NVIDIA
encoding and browser1080p decoded/rendered performance plus combat/audio/reconnect/sequential-match acceptance.
No exact PuTTY deployment command is issued before the real public commit, release and trusted hashes exist.

## Commands

Build/prepare only from the project root, with Unity Editor closed:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Deployment\build-and-publish.ps1 `
  -Mode BuildOnly -Config .\Deployment\release-config.local.json `
  -PythonExecutable C:\Users\LNc\AppData\Local\Codex\BomRendererTools\python310\python.exe
```

Use `-UseOpenEditorBuild` instead when the existing Editor is open, idle and has no modal dialog.
After native validation and explicit publication approval, the same script supports `-Mode BuildAndPublish`
with `-ApprovePublication`. Configuration must approve the exact inventory/archive/bootstrap hashes.
`-DryRun` does not build, commit, push or publish.

After an actual authorized VPS installation:

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py \
  --renderer-dir /workspace/bom-renderer --seconds 60 --out /workspace/bom-renderer.shared/logs/perf-60s
```

Bootstrap performs anonymous download with pinned SHA256, safe ZIP extraction, per-file validation, private
configuration, bounded900s APT lock waiting, NVIDIA/X11/native preflight, detached setup/activation/startup and
health/rollback. Existing credentials and display/audio configuration are preserved. Pending dpkg/kernel/DKMS
configuration blocks installation; no forced repair, lock deletion, driver replacement or reboot is attempted.

Existing layout remains stable: `/workspace/bom-renderer` points into `.releases`; `.shared` holds private env,
logs/state. Activation failures restore the previous managed release. Cross-VM publisher handover still requires
operator confirmation; no backend lease endpoint or cross-host singleton guarantee is invented.

## Evidence locations

`Logs/PublicRelease-20261123`: GitHub access check, source/history/LFS review, private CI run and private push receipts.
`Builds/Releases/VERSION`: inventory, publication security report, native report, manifest, checksums and archive.
These private evidence files are excluded from Git and public runtime assets.
