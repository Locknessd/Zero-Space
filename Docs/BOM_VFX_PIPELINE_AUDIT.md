# BOM VFX / streaming audit — 2026-11-21

Đã sửa source và thêm instrumentation. **PENDING VM VALIDATION** cho FPS, latency,
NVENC và ba RID của bản mới. VM đang tắt; không deploy, restart, sửa credential hoặc thay plugin production.
Giữ nguyên các thay đổi chưa commit; bản source trước đợt này ở `Logs/VfxPipeline-20261121/source-before`.

## Pipeline và bằng chứng

```mermaid
flowchart LR
  A[Unity animation / VFX / HUD] --> B[OpenGL render + final Game View]
  B --> C[Display RT → letterbox output → owned ring RT]
  C --> D[AsyncGPUReadback: fixed 8-slot ring]
  D --> E[Newest ready RGBA frame / timestamp / age limit]
  E --> F[Synchronous FFI call / native colour conversion]
  F --> G[WebRTC adaptation / encoder adapter]
  G --> H[NVIDIA H264 encoder instances / CUDA upload / NVENC]
  H --> I[LiveKit SFU]
  I --> J[FE receive / decode / compose]
```

| Nhận định | Phân loại / độ tin cậy | Bằng chứng |
| --- | --- | --- |
| Phiên VM cũ dùng NVENC, encode khoảng 3,3–3,7 ms | Confirmed theo log người dùng | NVIDIA H264 Encoder, hardwareEncoding=true, selectedBackend=Nvenc; không phải kiểm tra VM trong phiên này |
| Render/capture/FFI/encode có lúc cùng giảm 51–55 FPS | Confirmed theo mẫu cũ | Phù hợp thiếu frame từ phía upstream; chưa ghép timestamp VFX và FE, chưa xác định thủ phạm |
| Capture dùng AsyncGPUReadback, không chờ GPU trong hot path | Confirmed source / cao | `LiveKitFrameSource.cs:90–174`; slot sở hữu RT/buffer, callback giải phóng khi dispose |
| Readback 39–42 ms không đồng nghĩa block CPU 39–42 ms | Confirmed cách đo | Completion latency bao gồm driver/GPU và chậm gọi callback trên main thread |
| VFX clone đang active trước khi cấu hình có thể chạy OnEnable/playOnAwake sớm | Confirmed source / cao; tác động FPS chưa đo | Đã chuyển sang `BattleVfxPlayer.Pool.cs:15`, staging inactive |
| Predicate capture biến trong tìm pool/window tạo allocation theo cue | Confirmed source / cao | `BattleVfxPlayer.cs:581`, `BattleWeaponTrails.Sampling.cs:12`; thay bằng vòng lặp |
| Popup di chuyển mỗi frame cùng Canvas với HUD tĩnh | Confirmed source / cao; mức giảm CPU chưa đo | `BomSkillEffects.cs` tách nested Canvas, giữ cùng tọa độ/sorting, pool 12 |
| Vệt kiếm trước đó bake tối đa 97 pose/cue trong một frame | Đã xử lý ở đợt trước, được giữ lại | Sampling tăng dần, tối đa 12 mẫu/batch; không đổi contact/damage/timeline |
| CPU retarget/BakeMesh, UI rebuild hoặc shader compile lần đầu gây spike | Suspected | Có đường code; cần marker và frame time lúc combat để xếp hạng |
| GPU overdraw/shadows hoặc VM CPU quota gây tụt | Unverified | Utilization tổng 16–20% không xác định thread/GPU bottleneck |
| FE/network gây mất mượt thêm sau sender | Unverified | Không có source FE hoặc inbound stats đồng thời |

Không đổi MSAA 4x, render scale high 1,15, bóng, toon shader, particle count, effect size hay culling.
Build audit vẫn ghi mesh deformation CPU; điều này khác với OpenGL hardware rendering.
Không chuyển skinning sang GPU khi chưa đo và kiểm tra tương thích các đường BakeMesh.

Audit preview scene: **44 prefab, 343 ParticleSystem authored, 88 material riêng, 145 mesh particle system**;
87 material thuộc transparent queue. Đây là tài nguyên khai báo, không phải số particle/draw call đồng thời.
`Logs/VfxPipeline-20261121/vfx-assets.json` ghi shader, queue, pass, culling và instancing từng prefab.
Không bật instancing hàng loạt: billboard và shader không có procedural particle instancing không tương đương mesh instancing.

## Native / capture audit

SDK Unity 2.1.1; FFI source pinned `7f3ddc08bda60e318d4acdd1625b0723ac6c009f`.
Đã đọc cache source pinned trên máy, chưa đối chiếu binary của VM đang tắt.

- `livekit-ffi/src/room_apis/server/video_source.rs:101` nhận frame, chuyển buffer rồi gọi native source.
- `webrtc-sys/src/nvidia/h264_encoder_impl.cpp:207`: P4, ultra-low-latency, CBR, frameIntervalP=1.
  Giữ nguyên encoder settings; encodeMs hiện có không chứng minh cần đổi preset/VBV.
- Cùng file `:328`: copy I420 vào input CUDA rồi encode. `:410` khai báo native handle unsupported,
  I420 preferred và supports_simulcast=false cho một instance.
- `webrtc-sys/src/video_encoder_factory.cpp:692` dùng SimulcastEncoderAdapter: ba layer cần các
  encoder/session riêng. Không phải một NVENC instance tự tạo ba stream.
- Native không cung cấp queue residence/input-drop stats qua proto hiện tại: log `encoderQueueMs=n/a`,
  `encoderDroppedFrames=n/a`; không lấy chênh lệch FFI/encoded làm số dropped frame chính xác.
- SDK SendFrame gửi FFI đồng bộ, còn CUDA/encoder chạy qua WebRTC; đo `ffiSubmitP*Ms` riêng encodeMs.
- Vẫn có GPU→CPU transfer, conversion và CPU→GPU upload. **Không phải zero-copy.**
- Giữ screenshot/letterbox/Y-flip để tránh đổi HUD/orientation. Chưa có bằng chứng ba GPU copy pass là bottleneck.
- Giữ timestamp monotonic ở lúc capture, newest-ready policy, age limit và ring ownership khi reconnect.
- Reset cửa sổ counter khi source mới được tạo để không dùng counter nguồn cũ tính FPS nguồn mới.

## Instrumentation mới

Mặc định mỗi 5 giây; không đồng bộ GPU, không sort/allocate khi thêm sample vào histogram.
Histogram cố định bước 0,25 ms, bucket cuối dùng max quan sát cho tail ≥1024 ms; đây là percentile ước lượng.

| Log | Nội dung |
| --- | --- |
| `[StreamingPerf]` | Render/capture/FFI FPS; renderFrame/readback/captureToSubmit/ffiSubmit p50/p95/p99/max và sample count |
| Cùng log | CPU main/render/GPU frame percentiles nếu API có số đo; GPU 0/không có mẫu báo n/a |
| Cùng log | GC bytes/frame khi counter có sẵn, max allocation, gen0 collection; audio pump latency và drop delta |
| Cùng log | Cumulative counter cũ + `*Window` delta, captureSourceEpoch, VFX created/reused và active snapshot |
| `[StreamingWebRTC]` | SID/RID/dimension, encoded/sent FPS, encodeMs, encoder/hardware/backend, bitrate, RTT/loss, quality limitation |
| Cùng log | statsBatch/windowSeconds, request delay và packet send delay nếu proto có số liệu |
| `[StreamingLayers]` | Số outbound/encoding layer trong cùng batch, bằng chứng high1080/medium720/low360 đang encode |
| `[CombatVfx]` | UTC start/end animation, sequence, move/weapon/skill an toàn; queue cố định, flush theo log window |
| `[VfxWindow]` | Trước 1 giây, trong animation, sau tới 1 giây; FPS avg/min-frame và frame p50/p95/p99 |

Phase marker đo **animation/presentation scope**, không phải riêng thời gian GPU xử lý particle.
Particles có thể còn tồn tại trong đoạn after. Đoạn after bị cắt nếu action mới bắt đầu.
`fpsMin` trong VfxWindow là 1000/max frame interval, không phải min của FPS trung bình 5 giây.
`readbackStallsWindow` đếm completion latency ≥100 ms, không khẳng định CPU đã chờ GPU 100 ms.
`scheduleDropsWindow` là số slot thời gian bị lỡ; `busyDropsWindow` là capture ring bận.
Không cộng các counter cumulative giữa nhiều log. `captureToSubmitMs` không phải end-to-end latency FE.

Counter GC có thể không tồn tại trong release Player: báo unavailable, không giả số 0.
Nếu Unity counter không có và runtime xác nhận hỗ trợ counter .NET qua probe một lần khi khởi tạo,
log `gcAllocScope=MainThreadBetweenUpdates`: chỉ allocation main thread giữa hai Update, không phải toàn bộ DSP/worker.
GPU frame timing phụ thuộc backend/driver. Có thể dùng Development Build + Unity Profiler nếu cần;
không lấy GPU utilization hoặc cpuFrameMs vốn gồm pacing làm thời gian GPU/main-thread work.

## Simulcast 1080p / 720p / 360p

- Thêm ABI **`livekit_bom_simulcast_v2`**, low 640×360, medium 1280×720; high do Unity publish 1920×1080.
- Giữ v1 và profile 854×480 cho client/plugin cũ. Không thay protobuf hay native encoder factory.
- Unity thử v2; nếu plugin cũ chỉ có v1, vẫn stream 1080/720/480 và log **profileAbi=1**, low=854x480.
  Không báo nhầm low360. `LIVEKIT_VIDEO_LOW_HEIGHT=360` là yêu cầu, log/RID mới là bằng chứng.
- Target bitrate giữ 4500/3500/1400 kbps, FPS target 60 từng lớp. Tổng video target khoảng 9,4 Mbps;
  sender/SFU/network có thể thích ứng, không bảo đảm FE nhận cả ba.
- NVENC_REQUIRED selection/enforcement giữ nguyên; không tự chuyển software nếu NVENC không đáp ứng.
- Đạt 360p cần build native v2 trên Linux tương thích, ABI/dependency/probe 3 session và runtime per-RID.
  Nguồn Rust đã có unit test v1/v2/invalid profile; **native compile/session mới PENDING VM VALIDATION**.

## File thay đổi chính

- Streaming: `StreamingDistribution.cs`, `StreamingRuntimeDiagnostics.cs`, `BomVfxTelemetry.cs`,
  `LiveKitPublisher.Metrics.cs`, `LiveKitFrameSource.cs`; các partial Performance/Statistics/Video/Backend/Simulcast
  và lifecycle `LiveKitPublisher.cs` để đóng recorder.
- VFX: `BattleVfxPlayer.cs`, `BattleVfxPlayer.Pool.cs`, `BattleWeaponTrails.Sampling.cs`, `BomSkillEffects.cs`.
- Validation: `BomVfxPipelineValidation.cs`, Editor-only `BomVfxPoolProbe.cs`,
  mở rộng `BomCombatPerformanceValidation.cs`; test histogram/parser trong `Tools/BomRenderer/Tests`.
- Native: `bom_simulcast.rs`, `verify-simulcast-plugin.py`, manifest checksum đi kèm.
- Tools: collector/summarizer/FE helper, inspect-renderer-gpu.sh, renderer.env.example,
  package-linux-full.py và tài liệu này. Không sửa Desktop renderer.env hoặc auth/scene/prefab/shader assets.

## Local validation và số đo

- .NET: 2101 assertion battle/protocol/telemetry; histogram percentile/reset/tail và hot Add không allocation.
- Python 3.10: 38 test parser, config, native prepare, ABI/preflight và transactional install/rollback với fixture.
  Đây là synthetic failure-path tests, không phải Linux/NVENC hardware benchmark.
- Unity: pool inactive/OnEnable/reuse và audit prefab; combat regression 108 animation cases,
  236 sweep, 2152 blade comparisons, timing/contact/cleanup; pool/status/HUD checks.
- Linux graphical Player compile/build và readback ownership được kiểm tra qua quy trình build hiện có.
  Kết quả cuối/ZIP/checksum nằm trong `Logs/VfxPipeline-20261121`; native Linux build và FPS VM vẫn pending.

| Stage | Trước, theo log user | Bản mới |
| --- | --- | --- |
| Unity/capture/FFI | Idle ~59–60; có lúc ~51–55 | PENDING VM VALIDATION |
| NVENC | ~3,3–3,7 ms; FPS giảm theo input ở mẫu cũ | PENDING VM VALIDATION |
| Readback | ~39–42 ms, max >200 ms ở mẫu cũ | PENDING VM VALIDATION |
| SFU / decoded / displayed FE FPS | Không có log đồng thời | PENDING VM VALIDATION |

Không có benchmark before/after mới để khẳng định FPS drop đã hết.

## Build và staging VM mới

Cần build lại Unity Linux x64 Player cho C#/UI pooling/diagnostics. Giữ OpenGL Core, graphics và audio.
Menu: `Tools → Streaming → BOM → Build Linux Renderer`. Hoặc đóng Editor đúng cách rồi batch build:

```powershell
& 'D:/Unity Hub/6000.4.0f1/Editor/Unity.exe' -batchmode -quit `
  -projectPath 'D:/Unity/ZeroSpace' -executeMethod BomRendererBuild.BatchLinux `
  -bomBuildOutput 'D:/Unity/ZeroSpace/Builds/BomRenderer-Linux-VfxDiagnostics-20261121' `
  -logFile 'D:/Unity/ZeroSpace/Logs/VfxPipeline-20261121/LinuxBuild.log'
```

Upload đầy đủ ZIP và SHA256. **Không ghi đè thư mục production đang chạy.** Ví dụ staging trên VM mới:

```bash
cd /workspace
sha256sum -c BomRenderer-Linux-VfxDiagnostics-20261121.zip.sha256
test ! -e /workspace/bom-renderer-next
unzip -q BomRenderer-Linux-VfxDiagnostics-20261121.zip -d /workspace/bom-renderer-next
cd /workspace/bom-renderer-next
chmod +x BomRenderer.x86_64 ./*.sh Tools/BomRenderer/*.sh Tools/BomRenderer/Native/*.sh
```

Giữ credentials/config/display/audio riêng của VM; không thay bằng example.
Nếu cập nhật VM có bản cũ, copy renderer.env/local JSON riêng vào staging, không in nội dung.
Full ZIP chứa **bootstrap FFI**, không dùng để ghi đè plugin NVENC đã hoạt động.
Giữ plugin cũ + chạy lại ABI checker nếu chỉ thử C#/diagnostics (low giữ 480p với v1).
Để thử native v2/360p trong **staging của VM mới**, không đụng thư mục plugin cũ:

```bash
cd /workspace/bom-renderer-next
export PATH="$HOME/.cargo/bin:$PATH"
export CUDA_HOME=/usr/local/cuda-12.8
export CC=clang-21 CXX=clang++-21
export BOM_RENDERER_DIR="$PWD"
export BOM_NATIVE_TOOLS_DIR="$PWD/Tools/BomRenderer/Native"
export BOM_FFI_BUILD_ROOT=/root/bom-livekit-ffi-vfx-v2
unset CARGO_TARGET_DIR BOM_NATIVE_TARGET_DIR BOM_SOFTWARE_TARGET_DIR
bash ./setup-vps.sh --mode NVENC_REQUIRED --layers 3
python3 Tools/BomRenderer/Native/verify-simulcast-plugin.py --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so
python3 Tools/BomRenderer/Native/verify-nvenc-plugin.py --plugin BomRenderer_Data/Plugins/liblivekit_ffi.so --sessions 3
```

Setup không start Unity, publish hay cài driver. Dùng CUDA/clang thực tế đã xác minh nếu VM có đường dẫn khác.
Giữ DISPLAY=:0, Pulse/PipeWire, XAUTHORITY, SDL_IM_MODULE=none, XMODIFIERS=@im=none từ cấu hình đang hoạt động.
Sau khi được chấp thuận chuyển publisher, dừng supervisor/Player cũ bằng cơ chế hiện có trước khi đổi folder.
Không chạy hai instance chung identity. Khi thư mục mới ở `/workspace/bom-renderer`, chạy launcher:

```bash
cd /workspace/bom-renderer
bash ./run-game.sh
```

Chỉ chuyển service/path sau khi review; phiên Codex này không thay đổi live service.

## Thu thập 60 giây / nghiệm thu

```bash
cd /workspace/bom-renderer
bash Tools/BomRenderer/collect-vfx-performance.sh --renderer-dir "$PWD" --seconds 60
```

Collector chỉ đọc log, /proc, cgroup và optional pidstat/nvidia-smi; không đọc token/env/command line,
không start/stop Player. Output `logs/vfx-capture-*/summary.txt`, summary.json, publisher.jsonl, CPU/GPU và quota.
Summary percentile là thống kê của **các cửa sổ đo**, không phải global percentile toàn phiên.
Nếu log bị rotate/truncate, collector đánh dấu; thu lại khoảng ổn định.

Chạy idle, combat thường, chiêu nặng lặp lại và continuous battle ít nhất 10–20 phút.
Đợi publish/encoder khởi tạo xong ít nhất 10 giây trước khoảng đo steady-state.
So lần cast đầu với cast lặp lại để nhận diện shader/asset warm-up. Không đổi nhiều config cùng lúc.
Đối chiếu render/FFI với encode/send cùng UTC, từng RID, high=1920×1080, NVENC/hardware=true;
ba active RID phải có delta encoded >0 trong cùng statsBatch. Chưa phải bằng chứng FE đã decode 60 FPS.

Nếu thiếu source FE, mở `chrome://webrtc-internals` trước khi join và lưu dump sau khoảng đo.
Đối chiếu inbound-rtp framesPerSecond, framesReceived/Decoded/Dropped, freezeCount và
delta jitterBufferDelay / delta jitterBufferEmittedCount ×1000. Counter thiếu phải báo unavailable.
FE có RTCPeerConnection thật có thể dùng `Tools/BomRenderer/fe-inbound-diagnostics.js`;
gọi `await bomMeasureInbound(actualPeerConnection, document.querySelector('video'), 60)`.
Không giả API riêng của LiveKit để lấy peer connection. Giữ tab foreground; video-frame callback chỉ đo phía trình duyệt.

## Rollback

Giữ nguyên folder/config/plugin bản cũ. Trước cutover, chọn tên backup chưa tồn tại rồi đổi folder sau khi đã dừng service:

```bash
test ! -e /workspace/bom-renderer-before-vfx
mv -- /workspace/bom-renderer /workspace/bom-renderer-before-vfx
mv -- /workspace/bom-renderer-next /workspace/bom-renderer
```

Nếu regression, dừng supervisor/Player mới, kiểm tra không còn process rồi:

```bash
test ! -e /workspace/bom-renderer-vfx-failed
mv -- /workspace/bom-renderer /workspace/bom-renderer-vfx-failed
mv -- /workspace/bom-renderer-before-vfx /workspace/bom-renderer
cd /workspace/bom-renderer
bash ./run-game.sh
```

Nếu chỉ thay native, dùng backup `bom-native-before-*` do setup tạo; không trộn plugin/metadata khác phiên.
Không cần đổi room, identity, track, URL, token, Socket.IO hoặc game state để rollback.

Tham chiếu API: [FrameTiming](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/FrameTiming.html),
[Profiler counters availability](https://docs.unity.com/en-us/engine/6000.0/manual/analysis/profiler/counters-reference).
