# BOM Renderer Windows x86_64

Graphical Unity Player 6000.4.0f1. Giữ hai scene LoadingScene → BattleScene, gameplay/RAGE,
HUD/VFX, animation, Socket.IO, renderer ID/heartbeat/role, LiveKit token endpoint và game audio.
Không dùng Dedicated Server, Windows service Session 0, `-nographics`, `-nosound` hoặc `-quit`.

## Cài và chạy

1. Giải nén **toàn bộ ZIP** vào thư mục riêng. Giữ exe, `BomRenderer_Data`, `UnityPlayer.dll`, `MonoBleedingEdge` và launcher.
2. Đặt `BOM_RENDERER_ID` duy nhất, ổn định trong `renderer.env` (tạo từ example), ví dụ `win1`.
   Nếu Linux `gpu1` đang chạy thì không dùng lại ID đó. Room `bom-arena-live`, track `battle-camera` / `battle-audio`.
3. Double click **Start-Renderer.cmd**. Lần đầu nhập renderer token BE tại prompt ẩn.
   Dùng launcher này để nạp profile Windows; không mở trực tiếp BomRenderer.exe khi chưa có environment tương ứng.
   Token được lưu trong file local có ACL chỉ cho user hiện tại; không chia sẻ hoặc commit file đó.
   Có thể dùng `BomRenderer.local.json` riêng thay token env theo cấu hình runtime hiện có.
4. Giữ desktop session có graphics driver và audio output hoạt động. Không log off Windows khi renderer còn chạy.
   Trên VPS/RDP cần kiểm tra adapter thực và FPS khi disconnect/minimize; không suy ra GPU từ tên card đã cài.
5. Mở FE để kiểm tra stream và audio.

## Video và giới hạn native Windows

Bản cập nhật HP/K.O. dùng HP từ BE, damage trail, phản hồi hit và số damage từ pool.
K.O. chỉ chạy khi BE xác nhận knockout; snapshot không phát lại hiệu ứng cũ. Sau khi cập nhật,
kiểm tra một trận thường, multi-hit, hồi máu và trận kết thúc K.O., rồi trận kế tiếp cùng audio.
Kiểm tra Editor không thay cho nghiệm thu Player/FE và không bảo đảm 60 FPS bằng OpenH264.

Windows Direct3D chuẩn hóa chiều ảnh ngay trên GPU trước AsyncGPUReadback, theo graphics API và UV origin.
Không lật ảnh thêm ở FE/CSS. Nếu FE còn workaround lật riêng cho bản Windows cũ, hãy bỏ workaround đó.
Log `step=Capture.Orientation` cho biết baseline/effective flip; đường capture Linux giữ nguyên.

Render bằng Direct3D 11, sử dụng GPU mà Windows/Unity chọn; SystemInfo trong log là bằng chứng adapter thực.
`runInBackground` được bật. Graphics device phải hỗ trợ AsyncGPUReadback.
Native Windows FFI được build riêng từ pinned LiveKit commit `7f3ddc08bda60e318d4acdd1625b0723ac6c009f`.
FFI stock import trong SDK thiếu BOM exports nên không được dùng cho package này.

SDK hiện chỉ biên dịch NVIDIA encoder trong nhánh Linux của webrtc-sys/build.rs.
Windows candidate chủ động dùng **H.264 OpenH264 SOFTWARE**, không gắn nhãn NVENC/hardware encoding.
Giữ simulcast ABI2 / software capability1 / low480 contract1, ba lớp:

| Layer | Resolution | FPS target | Bitrate target |
|---|---|---:|---:|
| High | 1920×1080 | 60 | 6500 kbps |
| Medium | 1280×720 | 60 | 2500 kbps |
| Low | 854×480 | 60 | 1000 kbps |

Congestion control và CPU có thể giảm FPS/bitrate; không bảo đảm 1080p60 bằng software encoder.
Không chuyển thành single-layer khi ABI lỗi. Không đổi thành `NVENC_REQUIRED` với DLL Windows này.
Linux AUTO/NVENC deployment cũ vẫn giữ nguyên.

## Log, dừng và cập nhật

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Check-Status.ps1
Get-Content .\logs\Player.log -Tail 100 -Wait
powershell -NoProfile -ExecutionPolicy Bypass -File .\Stop-Renderer.ps1
```

Launcher chống process trùng thư mục và không in credential hoặc đưa token vào command line.
Status phân biệt process started với Publishing và giữ runtime three-layer/FE validation pending.
Cần ba RID khác nhau cùng thời điểm, dimensions đúng, encoded/sent counters tăng và FE decode có frame.
Audio lấy PCM từ Unity game mix, không cần microphone. Windows cần audio endpoint vật lý/virtual hoạt động;
trên Windows Server kiểm tra Windows Audio service và `audioCallbacks` / `audioPackets` trong log.

Cập nhật: dừng graceful, giữ folder cũ, giải nén bản mới vào folder khác và chuyển file config private bằng chính user.
Không thay DLL khi process đang chạy. Rollback bằng folder cũ, cùng renderer ID; chỉ một folder được chạy cho ID đó.
Không đóng gói renderer.env, local JSON đã điền, token/JWT, private key hoặc log vào ZIP.

Native ABI/export/load kiểm tra riêng với publish thật. Runtime combat/audio/LiveKit/FE và FPS:
**PENDING_WINDOWS_RUNTIME_VALIDATION** cho đến khi đo trên máy Windows đích.

## Gói build trong repo Locknessd/Zero-Space / dev

Phiên bản: **2026.12.28-r1**. ZIP được lưu bằng Git LFS trong `build/win`.
Tải bằng Download raw trên GitHub hoặc lệnh PowerShell bên dưới. File LFS pointer vài dòng không phải ZIP.
Không cần GitHub PAT để tải runtime từ repo public này. Token BE vẫn nhập qua prompt ẩn của launcher.

```powershell
Invoke-WebRequest -Uri 'https://media.githubusercontent.com/media/Locknessd/Zero-Space/dev/build/win/BomRenderer-Windows-x86_64.zip' -OutFile .\BomRenderer-Windows-x86_64.zip
if ((Get-FileHash -LiteralPath .\BomRenderer-Windows-x86_64.zip -Algorithm SHA256).Hash.ToLowerInvariant() -ne '0a4f532d8c8f420811c9e0aed3678eb42270403433d25373a96912cd484f294a') { throw 'SHA256 mismatch' }
Expand-Archive -LiteralPath .\BomRenderer-Windows-x86_64.zip -DestinationPath 'C:\BOMRenderer\20261228-r1'
cd 'C:\BOMRenderer\20261228-r1'
.\Start-Renderer.cmd
```

Nếu cập nhật, dừng bản cũ trước, giữ folder cũ để rollback, rồi copy riêng `renderer.env` hoặc local JSON
vào folder mới. Không commit config đã điền hoặc chạy hai bản cùng renderer ID.

Cú kết liễu mới: giữ pose 0.16s → tốc độ 22%/1.15s → hồi tốc 0.25s; thời lượng giới hạn theo deadline BE.
Local: 100 assertion trên pair thật, 4.850 assertion timing, C# compile và kiểm tra Player đã đạt.
Windows khởi động offline D3D11 đã đạt; LiveKit/audio/FE và FPS trong trận thật vẫn cần nghiệm thu.
