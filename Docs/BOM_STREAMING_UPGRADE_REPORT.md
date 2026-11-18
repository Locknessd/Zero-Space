# Báo cáo nâng cấp renderer — 2026-11-13

## 1. File thay đổi

Runtime publisher:
- Assets/Scripts/Streaming/LiveKitPublisher.cs
- Assets/Scripts/Streaming/LiveKitPublisher.Connection.cs
- Assets/Scripts/Streaming/LiveKitPublisher.Credentials.cs
- Assets/Scripts/Streaming/LiveKitPublisher.Video.cs
- Assets/Scripts/Streaming/LiveKitPublisher.Audio.cs (mới)
- Assets/Scripts/Streaming/LiveKitPublisher.Performance.cs (mới)
- Assets/Scripts/Streaming/LiveKitPublisher.Statistics.cs (mới)
- Assets/Scripts/Streaming/LiveKitFrameSource.cs (mới)
- Assets/Scripts/Streaming/GameAudioBuffer.cs (mới)
- Assets/Scripts/Streaming/GameAudioTap.cs (mới)
- Assets/Scripts/UI/BomStatusLabels.cs

Hai patch SDK nhỏ, không sửa proto hoặc native binary:
- Assets/client-sdk-unity-main/Runtime/Scripts/Video/RtcVideoSource.cs: hook timestamp capture,
  default của source khác giữ cách tính timestamp cũ.
- Assets/client-sdk-unity-main/Runtime/Scripts/Audio/RtcAudioSource.cs: overload queue size và tắt voice processing
  cho custom game mix; constructor cũ giữ queue/options native cũ.

Editor/build/validation:
- Assets/Editor/BomRendererBuild.cs
- Assets/Editor/BomRendererGraphicsScope.cs (mới)
- Assets/Editor/BomStreamingValidation.cs (mới)
- Assets/Editor/BomStreamingLocalTest.cs (mới)
- Assets/Editor/BomStreamingLocalTest.Run.cs (mới)
- Assets/Editor/LiveKitPublisherValidation.cs
- Assets/Editor/LiveKitPublisherOrientationValidation.cs

Host và viewer test:
- Tools/BomRenderer/run-renderer.sh
- Tools/BomRenderer/renderer.env.example
- Tools/BomRenderer/inspect-renderer-gpu.sh (mới)
- Tools/BomRenderer/probe-publisher-token.py (thêm kiểm tra quyền audio, không in JWT)
- Tools/LiveKitViewer/app.js
- Tools/LiveKitViewer/audio.js (mới)
- Tools/LiveKitViewer/index.html
- Tools/LiveKitViewer/Start-Viewer.ps1
- Tools/LiveKitViewer/Test-Tokens.ps1

Tài liệu: BOM_GPU_AUDIO_AUDIT.md, BOM_GPU_AUDIO_DEPLOY.md, báo cáo này và cập nhật BOM_RENDERER_DEPLOY.md.
Các file C# mới có .meta. Không sửa scene nguồn, GameManager, battle, Socket.IO, HP, animation hay server.

## 2–3. Bottleneck và tối ưu

Source cũ copy preview không dùng, chờ tick capture tiếp theo mới submit, copy màn hình cả lúc readback busy,
và thiếu số đo render/capture/WebRTC/audio. RGBA readback và software VP8 vẫn có chi phí cần đo trên host.
Giữ chất lượng URP hiện tại để tránh đổi hình ảnh khi chưa có profiling GPU pass.

Mặc định 720p30, vSync=0/target FPS trong standalone. Bounded one-frame GPU readback, persistent buffers,
timestamp tại capture, bỏ frame/tick trễ và bỏ preview Texture2D. Không lặp frame để làm đẹp FPS.
Thêm encoder selector thật, stats thật, English status, listener mix audio và cleanup cùng session.
Chi tiết: [audit](BOM_GPU_AUDIO_AUDIT.md).

## 4–6. GPU, NVENC và audio đã xác nhận đến đâu

| Hạng mục | Bằng chứng |
|---|---|
| GPU máy phát triển | Native Editor báo Radeon RX 570, ATI, Direct3D11 |
| GPU RTX 3060 Vast.ai | Chưa xác nhận bằng bản mới; cần step=Graphics và process/GPU probe trên VPS |
| GPU capture | Test Editor đọc AsyncGPUReadback thật và kiểm tra orientation pass |
| Zero-copy | Không; vẫn có GPU→CPU transfer |
| NVENC | API/enum và code liên quan trong native binary đã tìm thấy; chưa chạy NVENC trên VPS |
| Audio source/track | Tạo native track và cleanup 8 lần trong Editor pass |
| Audio truyền local | Listener thu tone thật, có PCM packets và audio RTP nhận ở subscriber |
| Video truyền local | Subscriber giải mã được frame thật qua local LiveKit server |
| Audio trên VPS | Chưa nghiệm thu; cần null sink/DSP và JWT cho microphone source |
| A/V sync nghe trên browser | Chưa đo; không khẳng định sample-accurate sync |

Local integration sử dụng server loopback riêng và room stream-check-*; không gọi BE production.
BOM mode tạm tắt chỉ trong test, fixture scene riêng; khôi phục env, audio mute và Play-mode start scene sau test.
Kiểm tra token riêng từ máy phát triển: HTTP 200, đúng roomJoin/room/canPublish và quyền camera + microphone.
Phép thử này chỉ lấy/đọc quyền token, không join production room hoặc tác động renderer VPS đang chạy.

Kết quả local, hai lần publish liên tiếp qua full disconnect/connect:

| Pass | Frame video đã giải mã | Packet audio RTP nhận | Peak PCM | Publications |
|---|---:|---:|---:|---:|
| 0 | 30 | 62 | 0.007071 | 2 |
| 1 | 30 | 50 | 0.007071 | 2 |

SID video/audio đổi sau full reconnect; mỗi lần vẫn đúng 1 video + 1 audio.
Handle hai track cũ đã closed sau disconnect; local server và fixture scene được dọn sau test.
Có một log native negotiation "wrong state: closed" khi teardown; không có managed exception trong kết quả test.
Không coi log này là lỗi publish thành công hoặc che nó. Nếu xuất hiện khi đang stream, cần đối chiếu SDK/server logs.

## 7. FPS trước/sau

| Môi trường | Trước | Sau |
|---|---|---|
| Vast.ai, trận đấu thật | Người dùng xác nhận có stream; chưa cung cấp số đo FPS | Chưa deploy/đo bản mới |
| Editor isolated local server | Không có baseline tương đương | Có decoded frame/audio RTP thật; không dùng làm FPS game/VPS |

Không có số tăng FPS được suy ra từ việc đổi target 60→30 hoặc từ số frame submit.
Log mới phân biệt rendered/captured/FFI/sent/encoded/viewer FPS để so sánh cùng workload trên VPS.

## 8–9. VPS và build lại

Cần build lại toàn bộ Linux Player vì C#, SDK managed hooks và profile thay đổi.
Đã build release thành công tại Builds/BomRenderer-Linux-Streaming-20261113.
Audit: Unity 6000.4.0f1, StandaloneLinux64, Mono2x, subtarget Player, OpenGLCore, native plugins ELF x86_64.
Executable và UnityPlayer.so đã kiểm tra ELF class 2 / machine 62.
Artifact gốc 221 file, khoảng 550 MB trước khi thêm tài liệu/checksum; không có BomRenderer.local.json.
Quét raw artifact không tìm thấy credential renderer runtime hiện có; không in giá trị credential.
File zip deploy loại thư mục BurstDebugInformation_DoNotShip; giữ nguyên *_Data và native libs cần chạy.
Menu Linux build có Player subtarget, OpenGL Core, scrub credential và native plugin audit.
Upload nguyên bộ executable, UnityPlayer.so, *_Data/plugins và scripts; giữ credential riêng trên host.
Hướng dẫn đúng /workspace/bom-renderer, NVIDIA/X11/VirtualGL, audio sink, FE audio, đo GPU/FPS và rollback:
[BOM_GPU_AUDIO_DEPLOY.md](BOM_GPU_AUDIO_DEPLOY.md).

## 10. Giới hạn và kiểm tra đã làm

- Compile SDK/runtime/editor với Unity references và standalone Linux defines thành công.
- Native Unity Editor offline: 147 checks pass, gồm graphics classification, English labels,
  token/video/backoff, audio handles/cleanup và GPU orientation.
- PCM .NET: 1.510 checks pass, SPSC concurrency, overflow/stale/order, resampling 10 giây không lệch quá 2 sample;
  steady-state buffer hot path 0 byte allocation sau warm-up. Không suy rộng ra toàn bộ SDK/Unity.
- Viewer JS syntax và fixture attach/filter/unsubscribe/reconnect/audio button pass;
  PowerShell viewer/token syntax pass; local test token có camera + microphone, không in JWT.
- Local AV integration hai pass thành công. Đây là full reconnect chủ động, chưa phải network-loss test trên VPS.
- Chưa có quyền SSH, chưa chỉnh driver/container, BE grant hoặc production FE; chưa đo NVENC/FPS/underrun VPS.
- Native audio API không nhận timestamp tùy ý; dùng sample clock/WebRTC group, vẫn cần kiểm tra A/V offset.
- Fallback resampler linear; ưu tiên Linux sink 48 kHz stereo. Giữ patch SDK khi cập nhật package sau này.
- Audio được pump trên main thread; stall vượt budget queue sẽ drop PCM thay vì tăng latency không giới hạn.

Artifact QA gốc ở Temp/BomStreamingUpgrade; không chứa renderer credential hoặc JWT production.
