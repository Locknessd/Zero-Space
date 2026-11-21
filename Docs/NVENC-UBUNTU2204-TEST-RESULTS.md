# Ubuntu 22.04 NVENC deployment audit — 2026-11-21

Local environment: Windows, Python 3.10.11 embedded runtime, GNU Bash toolchain.
User VM: Ubuntu 22.04.5/glibc 2.35/Python 3.10.12/RTX 5060 Ti — not accessed.

Local PASS: 31 tests, 15 Bash syntax checks, 20 Python compile checks, idempotent
patching of exact pinned Git source, and 122 protected Unity source files unchanged.
Installer tests use synthetic tools/libraries, including deliberate session/ABI failures
and an error after plugin replacement to verify automatic rollback. These are not Linux/GPU tests.

| Requested confirmation | Evidence / status |
|---|---|
| Matching deployment scripts/native source | SHA256 bundle manifest + root-copy verification; release ZIP inventory checks |
| Ubuntu 22.04/glibc 2.35/Python 3.10 actual logic | Real OS/libc detection, dependency compile/run, final ELF/eager-load checks implemented; local policy tests pass; Linux execution PENDING |
| NVENC_REQUIRED preserves CUDA 12.8 and refuses SOFTWARE | Shared profile tested with synthetic CUDA path; strict build/cache guards; actual CUDA compile PENDING |
| Actual plugin ABI/exports/dependencies/NVENC sessions before install | Mandatory ordered checks implemented; unavailable/missing/CPU backend fails; actual VM plugin PENDING |
| Old plugin backed up/preserved | Synthetic preflight/session failures and transactional rollback tests; real VM install PENDING |
| Complete ZIP including patch/probe | Packaging validation report; see sibling release JSON/SHA256 sidecar |
| Unity/env/identity/drivers/startup preserved | Native-only archive inventory + tests; no Unity source/build or private config edits |
| One complete VM command | `NVENC-UBUNTU2204-DEPLOY.md` |

Final local test counts, source-patch audit and archive hashes are recorded in
`Logs/NvencUbuntu2204-20261121/validation.json` and `package-validation.json`.

No actual NVENC runtime success, compiled plugin ABI compatibility, published FPS,
FE playback or 60 FPS achievement is claimed by offline tests. The package contains
the complete build/verification pipeline, not a precompiled verified NVENC `.so`.
