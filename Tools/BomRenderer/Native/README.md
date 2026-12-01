# Native FFI for separate NVENC VM staging

Pinned upstream: `livekit-ffi/v0.13.2`, commit
`7f3ddc08bda60e318d4acdd1625b0723ac6c009f`.
Unity SDK 2.1.1 uses the existing protobuf `VideoEncoderBackend` field.
No generated bindings, protobuf schema, audio or OpenH264 tuning is changed.

Read the build's `README-DEPLOY.md` and [native source audit](../../../Docs/NVENC-SOURCE-AUDIT.md) before installation.
The Windows-built Player contains the stock ABI-compatible FFI as a bootstrap library.
It is NOT the new NVENC/simulcast plugin. Setup must build/install the matching plugin on Linux.
Do not start NVENC_REQUIRED with a stock or older custom FFI.

The complete Player now includes this entire toolchain automatically. Root `setup-vps.sh` performs idempotent
GPU/X11/audio/native setup without starting Unity. The native-only transactional installer is
`Native/install-native-plugin.sh`; its backups are outside the entire Player folder. Root runtime commands
are `run-game.sh`, `stop-game.sh`, `restart-game.sh`, `check-status.sh`. See `README-DEPLOY.md` in the build.

## Reproducible Linux build

Ubuntu 22.04/glibc 2.35 or 24.04/glibc 2.39 x86_64, conditional on real host,
dependency compilation and final plugin ABI/loading checks. Git, Python 3.10+, Rust 1.97.1 from upstream
`rust-toolchain.toml`, Clang/Clang++ 21, CMake, pkg-config, protoc, binutils,
GLib and JPEG development packages. NVENC additionally needs the CUDA Toolkit
headers under `CUDA_HOME/include/cuda.h`, libcuda and libnvidia-encode from the
VM's working NVIDIA driver. Do not install a driver as a side effect of this workflow.

```bash
export PATH="$HOME/.cargo/bin:$PATH"
export CC=clang-21 CXX=clang++-21 CUDA_HOME=/usr/local/cuda-12.8
export BOM_NATIVE_BUILD_MODE=NVENC
bash ./build-linux-ffi.sh
```

Default source directory: `$HOME/bom-livekit-ffi-simulcast480-v2`.
Output on Ubuntu 22.04: `target/bom-vm-v2/nvenc-glibc2.35/release/liblivekit_ffi.so`.
`BOM_NATIVE_BUILD_MODE=SOFTWARE` uses a distinct target directory and deliberately
omits NVIDIA compilation. It preserves the upstream OpenH264 diagnostic path.
Both modes use `cargo --locked`, bundled pinned source archives including both submodules,
validated/idempotent patches and a build provenance JSON with hashes/tool versions.
Do not reuse an old incompatible checkout; select a fresh `BOM_FFI_BUILD_ROOT` if needed.

## Policy and evidence

- `NVENC_REQUIRED`: factory rejects silent H264 software fallback. Unity also
  refuses missing policy/backend/session evidence and rejects encoded software stats.
- `AUTO`: explicitly selects NVIDIA when the actual SDK probe succeeds; otherwise
  logs OpenH264 fallback. A native initialization failure closes that session
  before reconnecting with software. The software latch lasts until Player restart.
- `SOFTWARE`: selects OpenH264 explicitly; no NVENC session is required.

The additive BOM ABI includes simulcast configuration, policy version, compiled/session
flags, concurrent H264 session probing, and an initialization/encode failure counter.
A session probe opens and holds up to three actual NVENC sessions, then destroys them.
It is not a resolution-specific initialization, encoded-frame or throughput test.
Only runtime WebRTC NVIDIA encoder stats with encoded frames establish active hardware encoding.

The retained path is RGBA GPU readback -> CPU I420 conversion -> CUDA upload -> NVENC.
This is not zero-copy. CPU work remains. Upstream NVIDIA selects its first CUDA device;
there is no RTX model, UUID or driver-version lock. Validate selection on multi-GPU VMs.
Three actual active layers and their FPS remain VM acceptance tests, even if three probe sessions open.

Production uses **simulcast ABI v2**, low854x480, medium1280x720, high1920x1080, all target60 FPS.
Initial bitrate targets: 1000/2500/6500 kbps; bandwidth adaptation remains active.
ABI v1 and v2/360p remain exported for binary compatibility only. This release never falls back to them.
The additional `livekit_bom_simulcast_480_contract_v1` contract verifies the even-width encoder/signaling patch;
it does not prove actual outbound layers. `livekit_bom_pipeline_metrics_v1` exposes passive CPU conversion
and WebRTC dispatch counters. Setup requires both contracts and three session probes before launch.
`Source/source-manifest.json` records upstream/submodule commits and archive SHA256. `materialize-source.py`
uses these bundled sources, not an arbitrary Git checkout; choose a new build root for mismatched contents.
Cargo dependencies and the pinned `webrtc-a545de4` artifact still require network access on a fresh build VM.
See `Docs/BOM_SIMULCAST480_20261123.md` in the complete Player for runtime evidence and rollback.

`Native/install-native-plugin.sh` verifies the matching tool manifest, backs up before hardware/build checks,
and replaces the plugin only after build/ABI/session verification. Verification failure leaves
the original installed; replacement errors trigger rollback to the backup.
It never changes renderer.env, starts Unity or changes drivers/APT. Mode/layers select build/probes only.
The native-only entry point requires `BOM_RENDERER_DIR` to identify the complete stopped Player directory.
Root setup orchestrates it only when the candidate plugin cannot pass verification.
Do not regenerate a tool manifest on the VM to hide a mixed-version deployment.
## Superseded 2026-11-21 profile

The older diagnostics release selected640x360 using ABI v2. This release selects854x480 using the SAME ABI v2;
360p is retained only for legacy native callers. The production launcher refuses that older profile.
Use the current `README-DEPLOY.md` and `Docs/BOM_SIMULCAST480_20261123.md` for managed activation and rollback.
New native compilation, resolution-specific encoding and actual three-RID FPS remain PENDING VM VALIDATION.
