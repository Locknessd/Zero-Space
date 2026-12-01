# BOM Renderer: compiled runtime releases

CURRENT: both repositories and all runtime releases must remain PRIVATE. Use
[private token-based deployment](PRIVATE-README.md) and
[current handover](../Docs/BOM_PRIVATE_TOKEN_DEPLOY_20261123.md).
The former public/anonymous architecture below is superseded. No public distribution approval is requested or granted.

The owner stopped full Unity source/history migration. Unity development remains local.
Only compiled runtime and approved deployment tools are published; no Unity source commit or push is required.
Private GitHub is used only for minimal isolated native build inputs when needed.
Existing uploaded remote content is preserved. No original remote/history is changed, reset or deleted.
See [the scope and upload record](../Docs/BOM_RUNTIME_ONLY_RELEASE_20261123.md).

Public runtime includes compiled Unity assemblies/assets, which may be reverse engineered. Owner approval must cover
the compiled Player and bundled third-party dependencies. No license or redistribution permission is invented here.
Private native source, SDK source bundles, C#/C++/Rust gameplay/build sources, SSH worker, logs and debug symbols
are excluded from the public allowlist. Review `public-artifact-allowlist.json` and the publication security report.

## Current blockers

Public repository: https://github.com/s0nkate/bom-renderer-deploy.
Optional private native builds: https://github.com/s0nkate/bom-renderer-source.
The local FFI is bootstrap: BLOCKED_NATIVE_DISTRIBUTION. A staged archive containing that binary is a blocked
review artifact, not an installable production release. Publishing and bootstrap startup refuse it.
Build pinned native FFI on an Ubuntu22.04/glibc2.35 build host using the private Native tools, validate exports,
eager dependency loading, ABI2, exact854x480 and NVENC, then supply the binary and matching attestation.
No private native source may be published to solve this blocker without a separate explicit approval.

Private Linux NVIDIA build-host option (Docker/NVIDIA runtime must already be provisioned by its owner):

```bash
docker build -f Deployment/native-builder.Dockerfile -t bom-native-private Deployment
mkdir -p native-artifact
docker run --rm --gpus all --mount type=bind,src="$PWD",dst=/src,readonly \
  --mount type=bind,src="$PWD/native-artifact",dst=/out bom-native-private
```

The image does not copy private source or credentials. Source is mounted read-only; compiler output is separate.
No host NVIDIA driver is installed/replaced. Pin the resolved base image digest in your approved CI environment;
record tool versions/build provenance. This Docker build was not executed on the Windows workstation.
Use the resulting `.so` and `native-validation.json` in local release config; keep private provenance private.
The Docker build context is restricted by Deployment/.dockerignore; private Unity files/credentials are not sent.

## Windows release workflow

Copy `Deployment/release-config.example.json` to ignored `Deployment/release-config.local.json`.
Fill actual repository URLs/branches; leave approval booleans false until the owner has reviewed distribution.
Use `build-and-publish.ps1 -Mode BuildOnly` for local build/packaging without GitHub access.
Publish modes require `gh auth login`, `gh auth setup-git`, the local config and `-ApprovePublication`.
GitHub CLI installation if missing: `winget install --id GitHub.cli -e`.
Never paste GitHub tokens, renderer credentials, private keys or passphrases into chat or command arguments.

Local build-only example from the private project root (close Unity first for batch mode):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File Deployment/build-and-publish.ps1 -Mode BuildOnly
```

This only changes execution policy for that PowerShell process. It does not change the machine policy or grant
GitHub publication. If the Editor is already open, add `-UseOpenEditorBuild`; close any modal dialogs first.
Use `-PythonExecutable` and `-UnityExecutable` when their locations are not on PATH/default config.

The original project remote is preserved. Public Git checkouts and release staging are outside the Unity project.
Source/history uploading entry points are disabled, including when old source approval flags are present.
Only the actual compiled runtime and allowlisted tools are scanned and packaged for publication.
Candidates are prereleases with PENDING_VM_VALIDATION. Stable promotion requires reviewed runtime evidence and
separate approval; local compilation, ABI checks and session probes cannot establish actual 3-layer encoding.
`native-ffi-candidate.workflow.yml` is a manual private-repository Actions build on actual Ubuntu22.04/CUDA12.8.
The identical authorized workflow is at `.github/workflows/native-ffi-candidate.yml` in the private repository.
It runs only on manual dispatch, after the authenticated account grants GitHub's `workflow` permission.
It builds the pinned source, verifies ELF/dynamic dependencies/ABI2/exact480 and compiled NVENC capability without
using a production VM. Its private artifact is not a public release. No GPU session, WebRTC hardware frames or FPS
are claimed by this job; the anonymous VPS installer must still validate actual hardware before starting Unity.

## VPS one-command install

After an authorized public release, the publisher prints one ready-to-paste PuTTY command containing the ACTUAL
repository, immutable bootstrap commit, independently trusted bootstrap SHA256, release version and archive SHA256.
It downloads bootstrap to a private temporary file, checks its hash, then runs it using Bash. No mutable curl-pipe-bash
or checksum fetched from the same untrusted mutable location is treated as authentication.
No exact public command can be generated until the real repositories and public commit/release exist.

VPS requires compatible NVIDIA provisioning from its provider, Ubuntu22.04/24.04 x86_64, root/sudo, HTTPS and Bash.
It does not require GitHub authentication, Unity Editor/license, WinSCP or a Windows upload.
The bootstrap downloads the prebuilt Player anonymously, checks archive/per-file hashes and safely stages it.
`NVENC_REQUIRED`, H264, native ABI2 and 1080/720/480 target60FPS at6500/2500/1000kbps are preserved.
Congestion control and GPU capability remain limiting factors; no software/single-layer fallback is allowed.

Existing stable layout is retained for compatibility:

```text
/workspace/bom-renderer -> bom-renderer.releases/<release>/
/workspace/bom-renderer.downloads/   # SHA-verified/resumable public downloads
/workspace/bom-renderer.releases/    # preserved old/new complete releases
/workspace/bom-renderer.shared/     # private renderer.env, transaction/service state and persistent logs
/workspace/.bom-native-backups/     # never inside Unity plugin paths
```

New VM prompts securely for the actual BOM_RENDERER_TOKEN via getpass; values are not echoed or logged.
Existing private env/display/audio settings are retained. DISPLAY/XAUTHORITY are detected/verified, not fixed to0/20.
The operator must confirm publisher handover; the existing backend owns renderer selection, and local PID locks
do not provide a cross-VPS lease. No new backend lease API has been invented. Stop the previous VPS publisher first.
Legacy unmanaged installs require explicit takeover approval and their original supervisor stopped beforehand.

Setup does not start Unity until native/preflight checks pass. A detached transaction performs activation, health and
rollback after PuTTY disconnect. Systemd or the existing bounded supervisor keeps Unity running. Provider containers
need their startup hook for reboot recovery. Old releases/configuration are preserved; no automatic release deletion.

APT waits up to900 seconds by default, configurable using BOM_APT_LOCK_TIMEOUT_SECONDS=1..7200.
Read-only lock observation identifies unattended-upgrades/apt.systemd.daily/dpkg holders; native DPkg::Lock::Timeout
handles acquisition races. Signature/permission/package errors are not retried. Locks are not deleted, processes
are not killed and security updates are not permanently disabled. Pending kernel/DKMS package state blocks setup;
the provider must resolve that host issue before dependency installation can safely continue.

## Operations and validation

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/stop-game.sh
sudo bash /workspace/bom-renderer/restart-game.sh
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py \
  --renderer-dir /workspace/bom-renderer --seconds 60 --out /workspace/bom-renderer.shared/logs/perf-60s
```

Status distinguishes CONFIGURED, NATIVE_PREFLIGHT_PASSED, RENDERER_STARTED, PUBLISHER_HEALTHY,
PENDING_MEDIA_VALIDATION, THREE_LAYERS_VERIFIED and FRONTEND_VERIFIED. Actual3-layer acceptance needs distinct
negotiated RIDs in one batch/SID/source epoch, dimensions1920x1080/1280x720/854x480, positive encoded/sent deltas,
NVIDIA H264 encoder, hardware=true and backendNvenc. Dynacast may pause unrequested layers; exercise all qualities.
Collect separate render/capture/readback/color-convert/FFI/encode/outbound/browser metrics at the same UTC.
No frontend60FPS claim without browser decoded/rendered frame evidence. This is not a zero-copy pipeline.

On activation failure the transaction restores the previous managed release. For later manual rollback, stop the
managed renderer, read `bom-renderer.shared/release.json`, verify `previous` is an immediate child of `.releases`,
atomically switch the stable symlink to it, then run that previous release's run-game.sh. Do not start two publishers.
