# Systemd deployment hotfix v2026.11.23.6

Base runtime: v2026.11.23.5. No Unity/native build or production VPS connection.

The generator used one generic quoting function for WorkingDirectory, ExecStart and Environment.
WorkingDirectory received literal quotes and was rejected as a non-absolute path.
The cleanup path unconditionally stopped the unit recorded in shared metadata. On a partial/fresh
installation this could target a nonexistent/unloaded unit and mask the original startup failure,
preventing the rest of rollback. The supplied final error alone does not identify which stop caller ran.

The hotfix uses directive-specific escaping and an unquoted safe absolute WorkingDirectory.
Both generated units are checked with systemd-analyze verify before replacing installed files.
Files are installed atomically, daemon-reload runs, and LoadState must be loaded before enable/start.
Unit configuration occurs before stopping an old release. Installation failures restore previous unit files.
Stop is skipped only for explicit not-found + inactive + no fragment/file; permissions, invalid units,
failed stop commands and restoration errors remain failures. Unloaded on-disk units trigger reload first.

Private CI: https://github.com/s0nkate/bom-renderer-source/actions/runs/45210031930

- Ubuntu 22.04: systemd 249.11-0ubuntu3.23, PASS.
- Ubuntu 24.04: systemd 255.4-1ubuntu8.18, PASS.
- Actual generated unit parser, original bad-quote rejection, automatic CPU fixture startup, resources,
  repeat deployment, independent gpu1/gpu2, upgrade, rollback, stopped and nonexistent service checks.
- GPU setup and health are stubbed only in the isolated fixture; real systemd manages fixture processes.
- Local: 94 deployment tests and 34 publication tests (one skipped) passed.

All 207 compiled runtime files match the base manifest. Native FFI SHA256:
0791abb048dc9b56d9b6e02fc8a875452a1cf9e772140dc52b5d950e6bcfd9db

Only deploy_services.py and deploy_release.py change inside the runtime, plus release metadata.
ABI2, NVENC_REQUIRED, H264, IDs, room/track names, audio and three-layer targets remain unchanged.
The working gpu1 VPS was not accessed. Fresh NVIDIA deployment and dual-VPS/media acceptance remain
PENDING_VM_VALIDATION; isolated systemd fixture success does not prove GPU/LiveKit performance.
