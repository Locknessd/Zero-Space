# BOM custom simulcast extension

The installed Unity 2.1.1 / FFI 0.13.2 exposes Simulcast but not custom lower layers.
Its Rust core supports VideoPreset; FFI conversion currently sets simulcast_layers to the default.
This extension adds one versioned C function and uses that existing core option. No protobuf/schema change.

Do not claim custom 1080/720/480 merely by setting Simulcast=true on the stock binary.

Build on a Linux x86_64 machine with the pinned upstream toolchain: Rust/cargo, clang 21+, cmake,
pkg-config, protobuf-compiler, build-essential, libglib2.0-dev, libclang-dev, libc6-dev and libjpeg-turbo8-dev.
Use the CUDA toolkit headers to compile the NVENC backend; set CUDA_HOME to that toolkit.
The driver libraries remain supplied by the GPU host/container runtime.

The native build tooling stays outside the Unity Player package. Upload this directory separately to
`/workspace/bom-native-tools` (or use the separate tooling ZIP), then:

```bash
cd /workspace/bom-native-tools
export CC=clang-21
export CXX=clang++-21
export CUDA_HOME=/usr/local/cuda
bash ./build-linux-ffi.sh
```

The script clones livekit-ffi/v0.13.2 into ~/bom-livekit-ffi-build, applies an idempotent patch,
runs the extension unit test, builds liblivekit_ffi.so, checks its exported symbol and prints SHA256.
It does not install libraries or restart the renderer.

After a successful native build, stop the renderer through supervisor and install into the actual plugin path:

```bash
cd /workspace/bom-renderer
mapfile -t candidates < <(find BomRenderer_Data -type f -name liblivekit_ffi.so)
test "${#candidates[@]}" -eq 1
plugin_path="${candidates[0]}"
cp -p "$plugin_path" "$plugin_path.before-bom-simulcast"
install -m 755 "$HOME/bom-livekit-ffi-build/target/release/liblivekit_ffi.so" "$plugin_path"
nm -D "$plugin_path" | grep ' livekit_bom_simulcast_v1$'
```

Set LIVEKIT_VIDEO_SIMULCAST=1 in the private renderer.env and restart through supervisor.
Unity selects 1920x1080 capture and sets the output window accordingly; no scene camera is replaced.
HIGH is 4500/6000 Kbps, MEDIUM 2500/3500, LOW 1000/1400 at 30/60 FPS respectively.
Each lower layer receives the same configured FPS. Check actual encoded sizes/FPS per RID in WebRTC logs.
Encoder scaler alignment can affect the exact low-layer width; report actual stats, not just preset dimensions.

For future Unity builds, copy the validated .so into the SDK's Linux plugin path without replacing its .meta,
then rebuild the Player. Keep the same upstream tag and preserve the old plugin for rollback.
The extension is specific to one renderer process and affects its simulcast video publications only.
Multiple independent publishers with different profiles in one process are outside this integration's scope.

Native compilation and 3-layer NVIDIA output were not tested on the Windows development machine.
Its stock plugin remains unchanged. See Docs/BOM_CONTRACT_UPDATE.md for validation status and supervisor setup.
