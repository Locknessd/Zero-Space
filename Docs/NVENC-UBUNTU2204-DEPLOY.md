# Native-only NVENC deployment: Ubuntu 22.04.5 / glibc 2.35

Pipeline: `bom-nvenc-vm-ubuntu2204-v2`, 2026-11-21.
Target VM reported by operator: RTX 5060 Ti 16GB, driver 580.105.08,
CUDA Toolkit 12.8.93, Clang 21.1.8, Rust 1.97.1, Python 3.10.12.
VM execution, native compilation, actual ABI loading and NVENC session results: **PENDING**.

This is a native tools/plugin update for the existing Unity Player. No Unity rebuild,
driver installation/replacement, renderer.env rewrite, startup or LiveKit publication occurs.
The ZIP contains scripts/source, not a locally built/tested NVENC binary.

## Audit findings and compatibility gates

1. The prior preflight unconditionally rejected Ubuntu 22.04. It now validates the real
   `/etc/os-release`, Linux x86_64 and `gnu_get_libc_version()` from the running process.
   Ubuntu 22.04 requires glibc 2.35, Ubuntu 24.04 requires glibc 2.39. Other combinations stop.
2. The latest repository builder was mode-aware; the reported unconditional software
   builder matches an older/mixed deployment. A hashed tool manifest now rejects missing
   or stale root scripts and native helpers before any build/install. Do not regenerate
   a manifest on the VM to make mixed files pass.
3. Python helpers used `hashlib.file_digest` ([introduced in Python 3.11](https://docs.python.org/3.11/library/hashlib.html#hashlib.file_digest)). They now use
   streaming SHA256 compatible with Python 3.10. Local tests run under actual Python 3.10.11
   on Windows; the VM's Python 3.10.12/Linux execution is still pending.
4. Native source remains pinned to LiveKit FFI 0.13.2 commit
   `7f3ddc08bda60e318d4acdd1625b0723ac6c009f`. Matching `patch-encoder.py`,
   `bom_encoder.rs` and `bom_nvenc_probe.inc` provide the strict factory guard,
   NVIDIA compiled/session probes and initialization/encode failure counter.
5. `NVENC_REQUIRED` sets an independent strict build flag and selects only the NVENC
   build. The shared profile refuses SOFTWARE, missing real CUDA headers, or stale/shared
   Cargo target overrides. An explicit CUDA_HOME is preserved exactly; no fake CUDA path
   is used in this mode. Only explicitly requested SOFTWARE uses the no-CUDA path.
6. Rust/Cargo 1.97.1, Clang/Clang++ 21 and actual GLib/GObject/GIO/JPEG development
   packages are checked. A C++20 dependency program is compiled, linked and executed
   on the VM, using the selected CUDA headers and requiring CUDA_HEADER_VERSION=12080.
   A directory named cuda-12.8 pointing at other-version headers is rejected.
   It is a CPU ABI check, not a native plugin or NVENC encode test.
7. After native build, the actual ELF must pass readelf GLIBC version requirements,
   `ldd -r`, eager `RTLD_NOW` loading and all eight required BOM/core FFI exports.
   On this VM, any GLIBC requirement above 2.35, unresolved dependency/symbol, or
   missing export prevents installation. GLIBCXX/CXXABI compatibility is also exercised
   by real dependency resolution/eager loading, not inferred from the OS name.
8. Compiled NVIDIA flags are queried from the actual plugin. Strict setup additionally
   requires the SDK NVENC backend and three simultaneous temporary H264-capable NVENC
   sessions (or one for `--layers 1`). No `--allow-unavailable` is passed in required mode.

CUDA 12.8 explicitly lists Ubuntu 22.04.5/glibc 2.35 in NVIDIA's
[qualified distribution table](https://docs.nvidia.com/cuda/archive/12.8.0/cuda-installation-guide-linux/index.html).
This does not prove compatibility of a particular prebuilt WebRTC artifact or custom plugin;
the final plugin gates above remain mandatory.

## Exact replacement and build command

Upload these files to `/workspace` first:

- `BomRenderer-NVENC-Ubuntu2204-Deployment-20261121.zip`
- its `.zip.sha256` sidecar

Stop the existing VM renderer/supervisor using your normal procedure before running
this block. It refuses an active renderer; it does not kill/restart Unity or contact LiveKit.
Run as the user owning `/workspace/bom-renderer` and the existing build toolchain.
Clang binaries may be named clang/clang++ or clang-21/clang++-21; actual major 21 is verified.

Copy/paste this single block:

```bash
bash <<'BOM_NVENC_DEPLOY'
set -Eeuo pipefail
umask 077
cd /workspace
sha256sum -c BomRenderer-NVENC-Ubuntu2204-Deployment-20261121.zip.sha256
renderer=/workspace/bom-renderer
test -f "$renderer/BomRenderer_Data/Plugins/liblivekit_ffi.so"
backup=$(mktemp -d /workspace/bom-native-tools-before-XXXXXXXX)
cd "$renderer"
for item in setup-vps.sh verify-vm-nvenc.sh verify-build-host.py verify-vm-drivers.py Tools/BomRenderer; do
  if test -e "$item"; then cp -a --parents -- "$item" "$backup/"; fi
done
cp -p BomRenderer_Data/Plugins/liblivekit_ffi.so "$backup/liblivekit_ffi.so"
if test -f renderer.env; then sha256sum renderer.env > "$backup/renderer.env.sha256"; fi
unzip -q -o /workspace/BomRenderer-NVENC-Ubuntu2204-Deployment-20261121.zip -d "$renderer"
python3 Tools/BomRenderer/Native/verify-tools-bundle.py --renderer-root "$renderer"
export PATH="$HOME/.cargo/bin:$PATH"
export CUDA_HOME=/usr/local/cuda-12.8
export CC=$(command -v clang-21 || command -v clang)
export CXX=$(command -v clang++-21 || command -v clang++)
export BOM_FFI_BUILD_ROOT="$HOME/bom-livekit-ffi-vm-ubuntu2204-v2"
unset CARGO_TARGET_DIR BOM_NATIVE_TARGET_DIR BOM_SOFTWARE_TARGET_DIR BOM_NATIVE_TOOLS_DIR
bash ./setup-vps.sh --mode NVENC_REQUIRED --layers 3
python3 Tools/BomRenderer/Native/verify-plugin-abi.py \
  --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --max-glibc 2.35
python3 Tools/BomRenderer/Native/verify-nvenc-plugin.py \
  --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --sessions 3
if test -f "$backup/renderer.env.sha256"; then sha256sum -c "$backup/renderer.env.sha256"; fi
printf 'Native verification finished. Tools backup: %s\nUnity was NOT started.\n' "$backup"
BOM_NVENC_DEPLOY
```

The archive replaces only four deployment-root helpers and the matching source Tools
directory/documentation. It has no Unity executable/Data directory, live renderer.env,
local JSON credentials, startup launcher replacement or NVIDIA driver.
No active LiveKit configuration/identity is changed. Existing `run-game.sh`, `start.sh`,
`run-renderer.sh`, DISPLAY/XAUTHORITY/Pulse settings remain at the deployment root.

`--mode` and `--layers` now control native build and probes only. They deliberately
do not rewrite runtime configuration. If renderer.env still selects SOFTWARE, a later
Player run will still select SOFTWARE until the operator explicitly changes it.
Changing that file or starting/publishing is outside this native-only deployment.

## Build caches, provenance and strict results

Default checkout: `$HOME/bom-livekit-ffi-vm-ubuntu2204-v2`.
Separate default outputs on this VM:

```text
target/bom-vm-v2/nvenc-glibc2.35/release/liblivekit_ffi.so
target/bom-vm-v2/software-glibc2.35/release/liblivekit_ffi.so
```

The source/lockfile stays pinned; CUDA_HOME invalidates the native Cargo build script.
The build uses matching NVIDIA sources and `USE_NVIDIA_VIDEO_CODEC`, not an encoder-name
environment label. A compiled-only native flag check must report nvencCompiled=true.
Setup then requires sdkNvencSessionAvailable=true, policyAbi=1 and all requested sessions.
Symbol presence alone is insufficient. FFmpeg first encodes 120 actual H264 NVENC frames
at 1080p60; FFmpeg success alone is also insufficient.

Installed audit files are `liblivekit_ffi.build.json` and `liblivekit_ffi.abi.json`.
They include source revision, tool versions, glibc, CUDA path, patch hashes, library SHA,
ABI requirements/dependency resolution and build mode. They do not assert active WebRTC encoding.

If the prebuilt `webrtc-a545de4` artifact produces newer GLIBC requirements or unresolved
symbols, setup stops and keeps the old plugin. Do not replace system glibc, fake the OS,
edit version strings or use an arbitrary WebRTC binary. The pinned SDK supports
`LK_CUSTOM_WEBRTC`; using it requires a matching WebRTC revision/headers/defines/library
built against glibc 2.35 and a fresh native build, followed by the same ABI gates.
No unverified replacement WebRTC artifact is supplied or automatically selected here.

## Preservation and rollback

After locking and confirming no running renderer, setup saves the old plugin/metadata
under `BomRenderer_Data/Plugins/bom-native-before-<UTC>.<unique>/` before hardware/build checks.
Verification failure leaves the installed plugin untouched and retains this backup.
New plugin/metadata are staged only after all checks; any shell-detected failure during
replacement triggers restoration of the prior plugin/metadata. SIGKILL, disk loss or
permission failure can prevent automatic recovery; the backup remains for manual recovery.

For manual rollback, stop the VM supervisor/renderer, use the exact printed backup path,
restore its `liblivekit_ffi.so` plus any previous audit metadata, then restore root helpers
and Tools from `/workspace/bom-native-tools-before-...` if rolling back the whole tool release.
Do not copy an unrelated older FFI from another SDK or start Unity during this procedure.

## What this deployment does not verify

No actual VM execution was available from the Windows workspace. Actual native compile/link,
glibc 2.35 loading, FFmpeg encode and SDK sessions still require the command above on the VM.
Temporary sessions do not establish resolution-specific SDK encoder initialization,
three published RIDs, hardwareEncoding=true during WebRTC, 60 encoded FPS or FE decoded FPS.
Those require a separately authorized runtime test; setup never starts it.
