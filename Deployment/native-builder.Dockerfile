# Private build environment only. Source is mounted read-only at runtime, never copied into this image.
FROM nvidia/cuda:12.8.1-devel-ubuntu22.04
ARG DEBIAN_FRONTEND=noninteractive
RUN apt-get update && apt-get install -y --no-install-recommends \
    ca-certificates curl gnupg python3 git build-essential cmake pkg-config protobuf-compiler \
    libglib2.0-dev libjpeg-dev libasound2-dev binutils && rm -rf /var/lib/apt/lists/*
RUN curl -fsSL https://apt.llvm.org/llvm-snapshot.gpg.key -o /tmp/llvm.key && \
    gpg --show-keys --with-colons --fingerprint /tmp/llvm.key | \
    grep -q '6084F3CF814B57C1CF12EFD515CF4D18AF4F7421' && \
    gpg --batch --dearmor -o /usr/share/keyrings/llvm.gpg /tmp/llvm.key && \
    printf '%s\n' 'deb [signed-by=/usr/share/keyrings/llvm.gpg] https://apt.llvm.org/jammy/ llvm-toolchain-jammy-21 main' \
    > /etc/apt/sources.list.d/llvm21.list && apt-get update && \
    apt-get install -y --no-install-recommends clang-21 lld-21 && rm -rf /var/lib/apt/lists/* /tmp/llvm.key
RUN curl -fsSL https://static.rust-lang.org/rustup/dist/x86_64-unknown-linux-gnu/rustup-init -o /tmp/rustup-init && \
    curl -fsSL https://static.rust-lang.org/rustup/dist/x86_64-unknown-linux-gnu/rustup-init.sha256 -o /tmp/rustup.sha && \
    printf '%s  /tmp/rustup-init\n' "$(cut -d' ' -f1 /tmp/rustup.sha)" | sha256sum -c - && \
    chmod 700 /tmp/rustup-init && /tmp/rustup-init -y --no-modify-path --default-toolchain 1.97.1 && \
    rm -f /tmp/rustup-init /tmp/rustup.sha
ENV PATH=/root/.cargo/bin:$PATH CC=clang-21 CXX=clang++-21 CUDA_HOME=/usr/local/cuda-12.8
ENV BOM_NATIVE_BUILD_MODE=NVENC BOM_NATIVE_REQUIRE_NVENC=1 BOM_FFI_BUILD_ROOT=/build/bom-ffi
WORKDIR /src
CMD ["bash", "Deployment/build-native-artifact.sh"]
