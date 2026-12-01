# BOM runtime-only deployment — 2026-11-23

The owner revoked full Unity source/history migration. Deployment now packages only the compiled Linux Player
and required runtime tools for https://github.com/s0nkate/bom-renderer-deploy/releases.
The local Unity project, work in progress, history and original origin remain intact. No source commit or push
is required for runtime publication. Old source-upload entry points fail explicitly instead of resuming migration.

## Migration stopped

The local history uploader was stopped. GitHub import run45148253531 was cancelled and its workflow disabled.
Nothing already uploaded was deleted. At stop time the PRIVATE repository retained:

| Branch | Verified head | Content |
|---|---|---|
| feat/vast-vm-nvenc-h264-simulcast | ac83d2300c19ee6da9d5f9b0d1a2b56843ea7b18 | Partial old Unity project/history |
| import/approved-public-dev-20261123 | 014c0e5bbc2f1ce57d027f285f1a18e6b71e492b | Partial already-public ancestor/history |
| ci/native-ffi-20261123T091032Z | 0ba445a0a03ddae8648812e9c53b7d755d73c77c | Isolated native inputs and disabled import workflow |
| ci/native-ffi-20261123T091603Z | 9e8190ba7e2a29ca5b66e02e50b6171cbcc63dc0 | Isolated35-file native build inputs/workflow |

No latest uncommitted Unity work was pushed. Public deployment repository was still empty when scope changed.
The local HEAD remained8f56878e030ab8196522432118bf7032a44f3281 and original origin remained
https://github.com/Locknessd/Zero-Space.git. The previously added bom-source alias is retained, not used for deployment.

## Runtime build and native FFI

Reuse the validated local Player at `Builds/BomRenderer-Linux-Release-v2026.11.23.1`.
Deployment-only Python/Bash/native replacements do not require rebuilding the unchanged Unity managed Player.
The initially bundled FFI is bootstrap-only and must not be released as deployable.
Useful native build45145501641 was preserved; actual results are recorded separately after it finishes.
Only minimal isolated native inputs may use the private repository, without Unity assets or Unity history.

New release staging and public Git checkouts use `D:/BOMRendererDeploy/releases`, outside the Unity project.
The public Git repository contains exactly bootstrap.sh, README.md and release-channel.json.
The runtime ZIP excludes Assets/, Packages/, ProjectSettings/, source archives, .git, private env and keys.

The contract remains H264 NVENC_REQUIRED, policyABI1/simulcastABI2/exact480, target60FPS at
1920x1080/6500kbps,1280x720/2500kbps,854x480/1000kbps, under WebRTC congestion control.
Gameplay, shaders, HUD, VFX, audio, camera, Socket.IO and persistent LiveKit identity/track are unchanged.

## Prepare and publish

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Deployment\build-and-publish.ps1 `
  -Mode BuildOnly -ExistingBuild D:\Unity\ZeroSpace\Builds\BomRenderer-Linux-Release-v2026.11.23.1 `
  -ReleaseWorkspace D:\BOMRendererDeploy\releases -Version v2026.11.23.2 `
  -PythonExecutable C:\Users\LNc\AppData\Local\Codex\BomRendererTools\python310\python.exe
```

Publication requires an actual compatible FFI and explicit compiled-runtime/dependency redistribution approval.
The publication command accepts an already reviewed release directory; it never commits or pushes Unity source.
No exact one-line PuTTY command is issued before the public release and immutable trusted hashes exist.
After publication, that verified command performs download/setup/start/health automatically without a private clone.

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
```

Actual NVIDIA, NVENC WebRTC frames, three active RIDs and frontend60FPS remain PENDING_VM_VALIDATION.
Session probes, ABI checks and configuration alone never count as acceptance. No production VPS is accessed
or restarted in this local build/publication phase.
