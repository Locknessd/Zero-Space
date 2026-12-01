# BOM deployment hotfix: APT lock contention — 2026-11-23

Two reported deployments failed after a successful upload because unattended-upgrades held the dpkg
frontend lock, first PID6680 and then PID44884. The second PID is a different update process.
An earlier unlocked observation cannot guarantee the next installation will acquire the lock.
These failures happened before Unity startup; they do not establish a GPU, NVENC or LiveKit failure.

This release repackages the validated Simulcast480 Player with corrected deployment tools.
Unity Player, game data and native binaries are byte-for-byte unchanged; Unity was not recompiled.
Production targets remain NVENC H264 1080p/6500,720p/2500,480p/1000, target60 FPS, ABI v2.
Three-layer hardware/runtime verification remains PENDING VM VALIDATION.

## Fix

`Tools/BomRenderer/Deployment/deploy_dependencies.py` retries only recognized APT/dpkg lock contention,
every10 seconds, for up to600 seconds per APT operation. Updates, dependency simulation and installation
use the same helper. The simulation is repeated and NVIDIA driver changes rejected before each install attempt.
Signature errors, permission errors, missing packages and interrupted dpkg stop immediately.
The tool does not kill unattended-upgrades, remove locks, disable timers, reboot or replace NVIDIA drivers.

The Windows Editor package also contains the prior Browse fix for empty/invalid paths.
Credentials, renderer.env, GPU selection, X11/audio configuration and room/identity remain external and preserved.

## Use

Select the NEW folder `Builds/BomRenderer-Linux-Simulcast480-AptWait-20261123` in
**Tools → BOM Renderer → Deploy to VPS → Linux build folder**, then Deploy.
Selecting the previous folder uploads/reuses the old script, which still fails immediately on a lock.
On a new VM select your local private renderer.env as before; do not change tokens to fix this lock error.
Do not copy individual scripts into the old immutable release or regenerate its manifest on the VM.

Expected log during lock contention:

```text
stage=Dependency Installation status=waiting
Ubuntu package manager is busy; retrying in10s (bounded wait, up to600s).
```

When Ubuntu releases the lock, setup continues automatically. If the wait expires, inspect the running
package-manager process and unattended-upgrades log; no service is forcibly stopped by this hotfix.
Read-only diagnostics on the VM:

```bash
sudo lslocks -o PID,COMMAND,PATH | grep -E '/var/lib/dpkg/|/var/lib/apt/lists/|/var/cache/apt/archives/'
ps -p 44884 -o pid,etime,stat,comm
sudo tail -n 30 /var/log/unattended-upgrades/unattended-upgrades.log
```

Real VM lock release/retry and subsequent native compilation are not locally verified.
Tests use synthetic failures and a mocked clock; no package manager or service is started/stopped by tests.
Local reports and package hashes: `Logs/AptWait-20261123`.
