# NVENC migration test results — 2026-11-21

Status: local source/Editor/Linux Player build validation **PASS**;
**native Linux compilation and actual VM hardware/FE verification PENDING**.

| Check | Result / evidence |
|---|---|
| Pinned SDK API/source audit | Confirmed: Unity SDK 2.1.1, FFI 0.13.2, NVIDIA backend exists in pinned source |
| Native patch on exact pinned Git source | PASS, idempotent; `Logs/NvencVm-20261121/native-patch-validation.json` |
| Protobuf/generated C# bindings | Unchanged; existing encoder-backend field reused |
| Host Python tests / Bash syntax | PASS: 19 tests, 14 Bash syntax checks, 13 Python compile checks |
| Unity Editor compile / policy / capture / audio / HUD checks | PASS: 12 mode policy, 38 GPU ring, 147 streaming/audio, 15 profile, 124 HUD checks |
| New Linux Player build | PASS: Unity 6000.4.0f1, Mono2x, OpenGLCore, graphical Player subtarget |
| Deployment ZIP integrity / SHA256 / credential exclusion | Recorded in `Logs/NvencVm-20261121/package-validation.json`; sidecars accompany the ZIPs |
| Native Linux compiler/linker execution | PENDING: current environment is Windows without a Linux Rust/CUDA build host |
| A: actual FFmpeg NVENC 1080p60 encode | PENDING on separate VM |
| B: actual SDK NVENC sessions and published NVIDIA hardware frames | PENDING on separate VM |
| C: one-layer 1080p60 + FE decoded/rendered FPS | PENDING on separate VM |
| D: three active RIDs/dimensions/bitrate/FPS | PENDING on separate VM |
| E: sequential combat/reconnect/audio/leaks/CPU quota/network | PENDING on separate VM |
| F: NVENC 1-layer vs 3-layer vs software 3-layer comparison | PENDING on separate VM |
| G: exact GPU/SDK concurrent-layer limitation | PENDING; session capacity alone is not full encoder-init/throughput proof |

No new per-RID encoded FPS or FE rendered FPS has been measured. No NVENC operation,
60 FPS, low-latency threshold or successful VM publish is claimed by offline checks.
The user-reported historical OpenH264 performance is context, not a result of this build.

The Player ZIP bootstraps with the local stock FFI. The separate native build workflow
must produce and install the matching library on Linux before strict publishing.
It is not represented as a locally compiled/tested Linux NVENC binary.
See `NVENC-VM-DEPLOY.md` for mandatory preflight, tests, mode changes and full rollback.
