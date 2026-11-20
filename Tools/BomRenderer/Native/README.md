# OpenH264 restoration: exact three-layer publication

Target: 1920x1080 / 1280x720 / approximately 854x480, each up to 60 FPS.
Unity submits RGBA through the historical bounded asynchronous readback ring.
Native conversion to I420 and the upstream OpenH264 encoder are unchanged.
No NVENC requirement, CUDA toolkit, GPU model or encoder-factory patch is added.

The stock FFI shipped with the SDK does NOT export livekit_bom_simulcast_v1.
Run the supplied setup-vps.sh with this complete tool directory before requesting three layers.
It builds from a separate pinned checkout, verifies the ABI and backs up the installed plugin.

Build prerequisites on Linux x86_64:
Git, Python 3, Rust/rustup matching the pinned repository toolchain, clang/clang++ 21,
cmake, pkg-config, protoc, and GLib/JPEG development libraries required by upstream.
The previously prepared Vast.ai build environment already has these tools.
setup-vps.sh reports missing dependencies without modifying APT repositories or NVIDIA drivers.

    export CC=clang-21 CXX=clang++-21
    bash ./build-linux-ffi.sh

Pinned upstream: livekit-ffi/v0.13.2, commit 7f3ddc08bda60e318d4acdd1625b0723ac6c009f.
Default checkout: $HOME/bom-livekit-ffi-openh264-20261121.
Output: target/bom-openh264-v1/release/liblivekit_ffi.so inside that checkout.
The patch only adds lower-layer presets/configuration. Protobuf, audio, authentication,
rate control and encoder threading remain upstream implementations.

Three software encoders cost more CPU than one. 60 FPS is a target, not a verified capability.
Legacy NVENC diagnostic files in this source directory are unused by this workflow.
