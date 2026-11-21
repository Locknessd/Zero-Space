# Native FFI for separate NVENC VM staging

Pinned upstream: `livekit-ffi/v0.13.2`, commit
`7f3ddc08bda60e318d4acdd1625b0723ac6c009f`.
Unity SDK 2.1.1 uses the existing protobuf `VideoEncoderBackend` field.
No generated bindings, protobuf schema, audio or OpenH264 tuning is changed.

Read `NVENC-VM-DEPLOY.md` and `NVENC-SOURCE-AUDIT.md` before installation.
The Windows-built Player contains the stock ABI-compatible FFI as a bootstrap library.
It is NOT the new NVENC/simulcast plugin. Setup must build/install the matching plugin on Linux.
Do not start NVENC_REQUIRED with a stock or older custom FFI.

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

Default checkout: `$HOME/bom-livekit-ffi-vm-ubuntu2204-v2`.
Output on Ubuntu 22.04: `target/bom-vm-v2/nvenc-glibc2.35/release/liblivekit_ffi.so`.
`BOM_NATIVE_BUILD_MODE=SOFTWARE` uses a distinct target directory and deliberately
omits NVIDIA compilation. It preserves the upstream OpenH264 diagnostic path.
Both modes use `cargo --locked`, recursive submodules, the same pinned commit,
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

`setup-vps.sh` verifies the matching tool manifest, backs up before hardware/build checks,
and replaces the plugin only after build/ABI/session verification. Verification failure leaves
the original installed; replacement errors trigger rollback to the backup.
It never changes renderer.env, starts Unity or changes drivers/APT. Mode/layers select build/probes only.
Read `NVENC-UBUNTU2204-DEPLOY.md` for the current native-only replacement procedure.
Do not regenerate a tool manifest on the VM to hide a mixed-version deployment.
