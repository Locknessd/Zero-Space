# Deploy BOM Unity renderer và LiveKit

**Checkpoint 2026-11-21:** cấu hình hiện tại là H.264, tối đa 1920×1080 / 60 FPS,
ba lớp 1080p/720p/480p với giới hạn bitrate 4500/3500/1400 Kbps.
`NVENC_REQUIRED` từ chối fallback CPU; AUTO và SOFTWARE vẫn là lựa chọn rõ ràng riêng.
Capture đang dùng RGBA AsyncGPUReadback, ring 8 slot; `LIVEKIT_GPU_I420=0`.
Không khẳng định zero-copy hoặc NVENC/60 FPS thực tế khi chưa có phép đo trên VM.

Bản full gồm Player và tools: `Builds/BomRenderer-Linux-Full-Ubuntu2204-20261121.zip`.
Đọc `README-FIRST.txt` trong bản full; cấu hình riêng được cung cấp ngoài repository.
[Native Ubuntu 22.04/glibc 2.35 và rollback](NVENC-UBUNTU2204-DEPLOY.md),
[kết quả kiểm thử và phần còn chờ VM](NVENC-UBUNTU2204-TEST-RESULTS.md).
Native NVENC phải được build/verify trên VM trước khi mở Player; không tự start trong setup.

Các mục bên dưới là lịch sử cấu hình trước checkpoint này.

**2026-11-20, 1080p GPU:** profile hiện tại là **tối đa 1920×1080 / 60 FPS / 4500 Kbps H.264**.
Ưu tiên NVENC, chuyển màu I420 trên GPU, một lớp video để ưu tiên FPS; giữ đồ họa/UI/VFX/audio và battle.
Xem [build, native NVENC và kiểm chứng thực tế](BOM_GPU_1080P60.md). Các profile phía dưới là lịch sử.

**2026-11-20, khôi phục trước 6000 Kbps:** mặc định hiện tại là **1280×720, 60 FPS, 4500 Kbps H.264**.
Giữ UI/VFX/shader/audio và URP high. `LIVEKIT_REQUIRE_HARDWARE_RENDERING=1` kiểm tra GPU render độc lập
với NVENC; SOFTWARE/0 vẫn phát video. Xem [build và cập nhật VPS](BOM_720P_RESTORE.md).
Các profile 1080p/1440p dưới đây là lịch sử trước lần khôi phục này.

**2026-11-19, khôi phục 1080p:** mặc định mới là **1920×1080, 60 FPS, 6000 Kbps H.264**.
Giữ HUD v2, VFX, shader, MSAA/bóng và audio. Xem [bản build và cập nhật VPS](BOM_1080P_RESTORE.md).
Env riêng trên VPS vẫn ưu tiên; updater mới giữ lựa chọn encoder và hardware policy đang có.

**2026-11-19:** [HUD v2, 2560×1440/60 FPS, 12 Mbps và kiểm chứng GPU](BOM_UI_V2_1440P_DEPLOY.md).
Đây là cấu hình trước khi khôi phục 1080p; vẫn giữ HUD v2 và vị trí trạng thái để tránh HUD của FE.

**2026-11-18:** Preset high mới là **1920×1080, 60 FPS, 6000 Kbps**, URP scale 1.15,
MSAA 4×, bóng 4K và anime outlines. Xem [UI/VFX/chống trôi sân và rollout](BOM_PRESENTATION_UPGRADE_20261118.md).
Env riêng trên VPS vẫn ưu tiên hơn mặc định: cần chạy updater để bỏ cấu hình 720p cũ.
Đây là mục tiêu cấu hình; chưa có phép đo FPS/GPU của bản mới trên VPS. Giữ plugin NVENC đang hoạt động.

**Hợp đồng mới (UNITY_INTEGRATION (1)):** [reconnect, simulcast và supervisor](BOM_CONTRACT_UPDATE.md).
Custom 1080/720/480 cần native extension được build riêng; bản stock không tự có ba lớp chỉ nhờ đổi env.

**2026-11-14:** RTX 3070 dùng cấu hình mới 720p60, 4500 Kbps, H.264 NVENC và ring readback có giới hạn.
Xem [triển khai và kiểm chứng RTX 3070](BOM_RTX3070_NVENC.md). Phần 720p30/VP8 bên dưới là baseline trước đó;
bản ZIP ngày 2026-11-13 chưa có ring buffer và kiểm tra bắt buộc encoder của lần nâng cấp này.

Cập nhật 2026-11-13. Chuẩn bị cho máy renderer Windows/Linux x64 có GPU.
Không có thông tin SSH/VPS để thực hiện deploy trực tiếp trong phiên này.

## Cấu hình production

- Socket.IO: https://bom.0space.ai, path /socket.io, websocket, renderer auth runtime.
- Token Endpoint: https://bom.0space.ai/api/livekit/publisher-token.
- Room cố định: bom-arena-live. Identity: unity-bom-arena-live. Track: battle-camera.
- Server URL LiveKit để trống; endpoint phải trả server_url và participant_token thật.
- Một renderer cho mọi trận nối tiếp, một track chung cho viewer FE. Không restart giữa các trận.
- Preset mới 1280×720/30 FPS, 2000 kbps, VP8/AUTO; 60 FPS và H264/NVENC sau khi đo thực tế.
- Có publisher game audio battle-audio, cần JWT cho microphone source và audio sink/DSP hoạt động trên host.

Người dùng xác nhận ngày 2026-11-13 bản cũ đã stream video thành công và Socket.IO/events hoạt động.
Lỗi 503 ngày 2026-11-12 là dữ liệu lịch sử. Bản nâng cấp GPU/audio mới chưa được nghiệm thu trên VPS.
Xem [audit GPU/audio](BOM_GPU_AUDIO_AUDIT.md) và [rollout Vast.ai](BOM_GPU_AUDIO_DEPLOY.md).

## Build trên máy phát triển

1. Đợi Unity import/compile xong. Chạy menu Validate 10 Weapons and Export BE Manifest để bàn giao BE.
2. Chạy Tools → Streaming → BOM → Build Windows Renderer hoặc Build Linux Renderer.
3. Chọn thư mục output riêng, ví dụ Builds/BomRenderer-Linux. Menu build hai scene LoadingScene/BattleScene.
4. Bản build chứa shader trong Resources; scene copy lúc build được xóa token test cũ, không sửa scene nguồn.
5. Credential local không được copy. Điền credential riêng trên máy renderer sau khi upload.

Khi cần stack C# có số dòng: dùng **Build Linux Diagnostic Renderer** trong cùng menu.
Đây là Development + Script Debugging, vẫn có scrub credential; không bật Wait For Managed Debugger.

Đã thấy Linux Build Support (Mono) cho **6000.4.0f1** trên máy phát triển khi kiểm tra 2026-11-12.
Nếu build trên máy khác, cài module tương ứng qua Unity Hub trước.
Code compile không đồng nghĩa đã tạo được player Linux. Không dùng Dedicated Server build hoặc -nographics.
Menu build chọn rõ Player subtarget và kiểm tra native plugin Linux phải là ELF x86_64.
Output có `linux-build-audit.json`; kèm `UnityPlayer_s.debug`/`LinuxPlayer_s.debug` khi khớp engine binary.

Batch build (đóng Editor đang mở project trước; sửa đường dẫn output theo máy):

```powershell
& 'D:/Unity Hub/6000.4.0f1/Editor/Unity.exe' `
  -batchmode -quit -projectPath 'D:/Unity/ZeroSpace' `
  -executeMethod BomRendererBuild.BatchLinux `
  -bomBuildOutput 'D:/Unity/ZeroSpace/Builds/BomRenderer-Linux' `
  -logFile 'D:/Unity/ZeroSpace/Logs/BomRendererBuild.log'
```

Dùng BatchWindows nếu build Windows. Batchmode ở đây dành cho build; khi chạy renderer không tắt đồ họa.
Build có thể chuyển platform theo target được chọn; không chạy khi đang Play hoặc có công việc Editor chưa lưu.

## Linux GPU renderer

Unity cần graphic device và AsyncGPUReadback. Dùng máy x64 có GPU/driver và display tương thích;
VPS CPU-only không được giả định đạt tốc độ render/encode yêu cầu.
X11/GPU display phải chạy và cho user renderer quyền truy cập. Xvfb đơn thuần không bảo đảm có tăng tốc GPU.
Đối chiếu OS/graphics với [Unity Player requirements](https://docs.unity3d.com/6000.4/Documentation/Manual/system-requirements.html).

Upload toàn bộ output build, gồm executable, *_Data, UnityPlayer.so và native plugins; không chỉ copy executable.
Đặt tại /opt/bom-renderer hoặc đổi đường dẫn trong service. Tạo user bom-renderer, cấp quyền thư mục cho user đó.

```bash
cd /opt/bom-renderer
chmod +x BomRenderer.x86_64 run-renderer.sh
cp renderer.env.example renderer.env
chmod 600 renderer.env
```

Sửa renderer.env trên VPS, điền BOM_RENDERER_TOKEN bằng credential được cung cấp riêng.
Điền DISPLAY thực tế và XAUTHORITY đúng user/session. Không đưa LiveKit API secret vào file này.
Launcher cũng chấp nhận BomRenderer.local.json cạnh executable; không cần lưu token hai nơi.

Chạy foreground bằng user renderer để xem lỗi đầu tiên:

```bash
./run-renderer.sh
```

Launcher kiểm tra credential/display/executable, từ chối -nographics và dùng flock để chặn instance trùng thư mục.
Log Unity tại logs/Player.log; không ghi token vào command line hoặc log.
Không mặc định chạy qua software renderer. Kiểm tra driver/GPU thực trước khi tăng FPS.

Launcher mặc định tắt IME bằng `SDL_IM_MODULE=none` và `XMODIFIERS=@im=none`.
Đây là workaround cho crash đã symbolicate ở `SDL_Fcitx_Init` trong môi trường container của renderer.
Đặt `BOM_RENDERER_DISABLE_IME=0` nếu cần tái hiện môi trường IME gốc khi debug.

## Vast.ai / container không có systemd

Container Vast.ai trong báo cáo dùng Ubuntu 24.04, RTX 3060, X11 `:20`; PID 1 không phải systemd.
Chạy `bash ./run-renderer.sh` dưới đúng user/display; dùng supervisor có sẵn của container để quản lý process.
Phần systemd bên dưới chỉ áp dụng cho host/VM có systemd làm PID 1.
Thông báo `System has not been booted with systemd` không tự chứng minh nguyên nhân SIGSEGV.

Nếu dừng ở `Keyboard Layout: default`, xem [phân tích crash Linux](BOM_LINUX_STARTUP_CRASH.md).
`debug-linux-startup.sh` đi kèm output hỗ trợ thu môi trường, strace và GDB mà không cần systemd.

Nếu Player shutdown sau khi đã khởi động, chạy `bash ./observe-renderer.sh` để ghi PID/exit status/signal.
Log lifecycle mới có UTC và build GUID. Xem [shutdown và token 503](BOM_SHUTDOWN_TOKEN_REVIEW.md).
`python3 ./probe-publisher-token.py` thử đúng POST có auth bằng env/local config, không in JWT hoặc credential.
Người dùng đã xác nhận workaround IME giúp player khởi động OpenGL và kết nối Socket.IO trên Vast.ai.
Đối với lỗi managed sau đó, xem [LiveKit/teardown diagnostics](BOM_LIVEKIT_CONNECT_DIAGNOSTICS.md).

## systemd

Service mẫu đã nằm trong output build và Tools/BomRenderer/bom-renderer.service.
Điều chỉnh User, WorkingDirectory, ExecStart theo VPS. Service không tự tạo X server hoặc cài driver.
Sau khi test foreground thành công:

```bash
sudo cp bom-renderer.service /etc/systemd/system/bom-renderer.service
sudo systemctl daemon-reload
sudo systemctl enable --now bom-renderer
sudo systemctl status bom-renderer
journalctl -u bom-renderer -f
```

Khi cập nhật build, dừng service trước khi thay file, upload đầy đủ rồi start lại.
Service restart nếu process crash; Socket.IO/LiveKit có reconnect riêng. Lỗi credential/cấu hình phải sửa ở host,
không dựa vào restart loop để vượt HTTP 401/403. Publisher retry có giới hạn; sau khi sửa BE có thể cần restart renderer.

## Windows renderer

Upload toàn bộ output Windows, dùng desktop GPU session có driver phù hợp. Chạy BomRenderer.exe.
Copy BomRenderer.example.json thành BomRenderer.local.json cạnh exe, enabled=true, điền rendererToken thực.
Hoặc cấp BOM_RENDERER_MODE=1, BOM_RENDERER_TOKEN và các env trước khi mở exe.
Không dùng credential scene hay LiveKit API secret. Muốn tự restart, tạo task theo chính sách host sau khi test thành công.

## LiveKit/VPS và FE

Renderer chỉ cần kết nối outbound tới BE và LiveKit/media. LiveKit server phải có TLS/public IP/ICE hợp lệ.
Mở các cổng media đúng cấu hình server, không chỉ HTTPS/WSS. Tham khảo
[LiveKit ports/firewall](https://docs.livekit.io/transport/self-hosting/ports-firewall/).
Nếu viewer ở mạng hạn chế, cấu hình TURN phù hợp. Có signaling Connected chưa chứng minh media đã tới viewer.

BE cấp publisher token cho room/identity trên. FE dùng /api/live/stream/token, chỉ subscribe track từ Unity.
FE giữ object-fit: contain, không lật thêm ảnh nếu Flip Video Vertically của publisher đang đúng.
Người vào muộn xem live hiện tại, không reset Unity. Chỉ báo đang xem khi decoded/rendered frames tăng.

## Nghiệm thu trước khi chạy liên tục

- Socket snapshot renderer YOU; không có renderer thứ hai giành identity.
- BE gửi slot đúng [bảng slot và pool](BOM_WEAPON_PROTOCOL.md), tổng HP/Block và deadline đủ cho clip.
  Unity chia đều tổng cho contact thật; không yêu cầu số hit BE khớp clip.
- Log có Connected → Publishing và SID thật, viewer có frame tăng; test bằng mạng ngoài VPS.
- Cả A/B dùng đúng prop, variant, VFX và HP/Block/Ultimate/tim/status trong video.
- Trận kế tiếp giữ room/session; rút mạng rồi nối lại không replay trận hoặc nhân đôi track/VFX.
- Không có TIMEOUT ở trận bình thường; thử crash/restart host/service đúng cách.
- Token không nằm trong artifact cấu hình mẫu, repository, command line hoặc log.
