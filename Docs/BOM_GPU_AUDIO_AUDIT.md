# GPU, capture và audio renderer — 2026-11-13

**2026-11-14:** audit dưới đây ghi nhận baseline cũ. Pipeline hiện tại đã chuyển từ một readback sang ring tối đa
8 slot và có kiểm tra encoder thực tế. Xem [RTX 3070 / NVENC](BOM_RTX3070_NVENC.md) cho thay đổi và giới hạn mới.

## Trạng thái và phạm vi

Theo người dùng, bản đang deploy đã stream video thành công, nhận Socket.IO/events và chạy liên tục.
Bản nâng cấp trong repository chưa được nghiệm thu trên Vast.ai. Không thay battle, HP, animation, event ordering,
room bom-arena-live, identity unity-bom-arena-live, track battle-camera, token endpoint hoặc IME workaround.

## Audit source trước khi sửa

| Hạng mục | Kết quả |
|---|---|
| Unity | 6000.4.0f1, Linux x86_64 graphical Player, Mono module đã có |
| SDK | LiveKit package 2.1.1; version.ini pin FFI v0.13.2 |
| Linux Graphics API | YAML lúc audit chưa có entry Linux; log VPS cũ OpenGL 4.5. Build mới ghi rõ OpenGL Core |
| Quality | Standalone High Quality, vSync=0; chưa có targetFrameRate trong script game |
| URP BattleHigh | HDR, MSAA 4x, shadow map 2048, 2 cascades, shadow distance 32, SRP Batcher |
| Camera/listener | BattleScene có AudioListener enabled cùng GameObject với camera |
| Audio settings | Unity Audio enabled, sample rate theo device, mặc định stereo |
| CPU/graphics flags | m_MTRendering=1, graphics jobs disabled; serialized gpuSkinning=0, meshDeformation=0 |
| Capture | EOF Game View + overlay HUD hoặc existing camera targetTexture; letterbox vào output RT |
| SDK texture source | GPU flip, GPU copy sang Texture2D preview, AsyncGPUReadback vào NativeArray persistent |
| Send | SendFrame tại capture tick kế tiếp; SDK gắn timestamp thời điểm submit |
| Video | Serialized scene 1280x960, 60 FPS, 2 Mbps, VP8; không có số đo FPS VPS trước sửa |
| Audio | Chưa có publisher game mix. BasicAudioSource SDK chỉ thu một AudioSource và gọi Play/Stop nguồn đó |

Không có ReadPixels/GetPixels/Apply/EncodeToPNG trong publisher runtime. Các API này có ở test Editor hoặc webcam SDK,
không thuộc đường capture trận đấu. Không sửa chúng chỉ vì xuất hiện trong tìm kiếm toàn project.
Mapping texture được SDK thực tế hỗ trợ: RGBA32/Rgba, ARGB32/Argb, BGRA32/Bgra và RGB24/Rgb24.
Source mới chọn RGBA32/Rgba, stride width*4; không đưa texture HDR/float trực tiếp vào encoder.

## Bottleneck/rủi ro đã xác định từ source

- Copy texture preview không dùng tới, thêm GPU texture/copy và tài nguyên cleanup.
- Submit gắn với capture tick tạo thêm chờ sau readback; capture cũ vẫn copy màn hình khi readback đang bận.
- RGBA GPU → CPU vẫn bắt buộc ở đường RtcVideoSource hiện tại, sau đó conversion/encoder native.
- VP8 không phải codec NVENC của RTX 3060. Software encoding có thể tốn CPU; chưa có số đo để định lượng.
- High URP có các pass MSAA/HDR/shadow đáng đo; chưa chứng minh chúng là bottleneck nên giữ nguyên asset/scene.
- Camera cinematic có BakeMesh/RecalculateBounds trên CPU để lấy framing bounds. Giữ nguyên để không đổi camera/pose;
  đây là vị trí cần profiler nếu main thread vẫn chậm. Không tự bật mọi graphics job/deformation mode khi chưa A/B.
- SDK GetStats, VideoEncoderBackend và audio PCM có thật. Không dùng Camera.Render thêm để tránh render đôi.
- Audio DSP phải có output backend chạy. Không có microphone không sao; không có audio sink/DSP thì tap không nhận PCM.

Giới hạn băng thông raw theo cấu hình: 1280x960x4x60 ≈ 295 MB/s; 1280x720x4x30 ≈ 111 MB/s.
Đây là phép tính trần dữ liệu readback, không phải FPS hoặc throughput đo thực tế.

## Tối ưu đã triển khai

- Preset 720p30 mặc định, 720p60 hoặc Custom qua Inspector; env cho width/height/FPS/bitrate/codec/encoder/audio.
- Standalone targetFrameRate theo FPS capture, vSync=0; không đổi timeScale hay simulation.
- Menu build Linux dùng OpenGL Core rõ ràng, bật frame timing stats rồi khôi phục PlayerSettings của máy phát triển.
- Log đủ graphics name/vendor/type/VRAM/version; từ chối publish bằng software rasterizer nhận diện được.
  Mesa tự nó không chứng minh software. Không tự chọn driver/GPU hay thoát Player khi cấu hình graphics không hợp lệ.
- Source video mới dùng ba RT ở đường Game View (display/output/flip), một NativeArray cố định; không có preview Texture2D.
- Tối đa một AsyncGPUReadback; không capture thêm khi busy. Chỉ submit mỗi buffer hoàn tất một lần.
- Submit ở Update độc lập lịch EOF capture; bỏ frame quá 100 ms; bỏ tick trễ, không replay queue/gửi lặp frame cũ.
- Timestamp capture dùng đồng hồ monotonic gắn epoch; SDK hook mới giữ timestamp qua readback.
- Cleanup chờ đúng request của source, không WaitAllRequests cho mọi hệ thống GPU trong runtime.
- WebRTC GetStats có một request pending; log encoded/sent FPS, encode time, encoder implementation nếu SDK trả về.
- Status dưới HP đã đổi sang English; màu tốt/xấu và lifetime từ BE giữ nguyên, không dùng caption tiếng Việt fallback.

## NVENC: khả năng và bằng chứng cần có

Proto hiện cài có TrackPublishOptions.VideoEncoder và EncoderBackendNvenc.
Binary Linux chứa tên NVENC/libnvidia-encode; đây chỉ là bằng chứng binary có code liên quan, chưa xác nhận runtime.
Publisher dùng đúng enum này khi chọn NVENC + H264. VP8/AUTO vẫn giữ đường tương thích đang dùng.
Xem [LiveKit hardware encoder support](https://docs.livekit.io/robotics/media/video/encoders/).

Chỉ xác nhận NVENC khi stats/native logs ghi encoder NVIDIA/NVENC và kiểm tra process bằng nvidia-smi phù hợp.
Không coi requestedEncoder=NVENC, powerEfficient=true hay nvidia-smi thấy GPU là đủ bằng chứng riêng lẻ.
Nếu FFI/native build hoặc driver không cung cấp encoder: giữ VP8/AUTO, hoặc kiểm tra bộ SDK+FFI đồng phiên bản.
Không tráo riêng .so từ phiên bản khác. Phương án nâng cao là native GPU-texture/encoded-frame adapter,
hoặc encoder ngoài + LiveKit Ingress; cần triển khai và nghiệm thu riêng, chưa thực hiện trong thay đổi này.

Đường hiện tại có GPU→CPU transfer, rồi có thể upload vào encoder. Không phải zero-copy kể cả khi NVENC hoạt động.

## Audio

GameAudioTap trên AudioListener nhận tổng mix, bao gồm nhạc và các AudioSource SFX/combat đi qua listener/mixer.
Không gọi microphone, không gọi lại Play/Stop nguồn game, không sửa sample buffer của Unity.
DSP thread chỉ resample/downmix vào SPSC ring cố định, không FFI/log/Unity API/lock/allocation.
Main thread lấy packet PCM stereo 48 kHz, 10 ms, tối đa 6 packet/tick; queue app 100 ms, stale threshold mặc định 60 ms.
Native queue cũng cấu hình 60 ms. AEC/AGC/noise suppression tắt để giữ nhạc/SFX.

Fallback resampler là linear interpolation, có downmix mono/quad/surround; ưu tiên output 48 kHz stereo trên VPS.
Đây không phải resampler band-limited dùng mastering audio; tránh output device 96/192 kHz nếu không cần.
Queue quá tải sẽ drop stale/overflow có counter, không tích lũy vài giây audio hay phát bù sau reconnect.

Audio/video cùng room, stream group battle-av; WebRTC native quản lý RTP/RTCP sync.
Video có capture timestamp; audio API này không nhận timestamp tùy ý, dùng sample progression và native clock.
Vẫn cần test tiếng chạm tay/đòn đánh để đo A/V offset; không khẳng định sample-accurate sync trước khi nghe/đo trên viewer.

Track battle-audio dùng SourceMicrophone như phân loại quyền LiveKit, không có microphone vật lý.
BE phải cấp canPublishSources=["camera","microphone"]. Giữ nguyên POST/auth/body endpoint.
Phép thử có xác thực từ máy phát triển ngày 2026-11-13 nhận HTTP 200, đúng room/roomJoin/canPublish,
có quyền camera và microphone. Không join room production, không in JWT; VPS phải dùng credential đúng.
Nếu token chỉ có camera, log cảnh báo và tiếp tục video. FE phải attach audio và cho phép người xem bấm bật tiếng.
Viewer test trong Tools/LiveKitViewer đã có nút Enable game audio; production FE cần làm tương tự.

## Đo đạc

| Log | Ý nghĩa |
|---|---|
| step=Graphics | Driver/device mà Unity thực sự báo, không lấy tên GPU từ cấu hình mong muốn |
| StreamingPerf renderFps | Chênh Time.renderedFrameCount trên wall clock |
| capturedFps / ffiSubmittedFps | Request readback / frame gửi FFI; không phải published FPS |
| busyDrops/scheduleDrops/staleDrops/readbackErrors | Backpressure, render tick trễ, frame quá cũ và lỗi GPU readback |
| readbackMs/maxReadbackMs/captureToSubmitMs/ffiSubmitMs | Thời gian đo tại từng bước local |
| maxFrameIntervalMs/gen0Collections | Khoảng frame lớn nhất và số lần GC gen0 trong cửa sổ |
| cpuFrameMs/gpuFrameMs | FrameTimingManager nếu bật Collect Frame Timings và driver cung cấp; nếu thiếu thì n/a |
| StreamingWebRTC sentFps/encodedFps/encodeMs/encoder | Delta counter WebRTC thật; lần đầu/field thiếu là n/a |
| audioQueueMs/OverflowFrames/StaleFrames/Packets/Peak | Queue PCM app, drop, lượng gửi và biên độ input |
| audioCaptureGapEpisodes | DSP không callback >200 ms, sau grace period; không phải số underrun phần cứng |

GPU utilization, NVENC utilization và CPU process lấy từ nvidia-smi/pidstat trên host.
Không tạo CPU/GPU % hoặc encoder latency nếu SDK/OS không cung cấp.
Chưa có FPS trước/sau trên Vast.ai. So sánh bằng cùng trận/camera/viewer/mạng, warm-up rồi lấy log ít nhất 5 phút.

## Kiểm tra

Đối chiếu API và compile Editor/Linux thực hiện bằng references Unity/SDK thật.
PCM checks: 1.510 assertions, SPSC concurrency, queue/drop/order và 10 giây resample 44,1→48 kHz;
không lệch quá 2 output sample, hot path buffer đo 0 byte allocation trên .NET 8 sau warm-up.
Không suy rộng phép đo này thành zero-allocation toàn bộ Unity/FFI pipeline.
Kết quả native Editor và build Linux được ghi ở báo cáo validation đi kèm sau khi chạy.
Chưa có nghiệm thu VPS cho audio playback, NVENC, graphics selection hay FPS mới.
Audio transport hiện pump ở main thread; stall dài hơn budget queue sẽ gây drop có counter.
Không cam kết audio không giật khi host/main thread đã quá tải.

Hướng dẫn deploy, lệnh GPU/audio, đo FPS và rollback: [BOM_GPU_AUDIO_DEPLOY.md](BOM_GPU_AUDIO_DEPLOY.md).
