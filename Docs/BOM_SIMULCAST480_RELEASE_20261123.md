# Bàn giao Linux NVENC simulcast480 — 2026-11-23

Đã sửa source, compile C# và build lại Linux graphical x86_64 bằng Unity6000.4.0f1.
**PENDING VM VALIDATION**: chưa compile native trên Ubuntu hoặc xác minh ba lớp NVENC thực tế của bản mới.
Chưa deploy, restart dịch vụ, thay plugin production, sửa credential hoặc thay driver trên VM.

| Gói | Byte | File |
|---|---:|---:|
| `Builds/BomRenderer-Linux-Simulcast480-20261123.zip` | 276272902 | 329 |
| `Builds/BomRenderer-Tools-Simulcast480-20261123.zip` | 12366506 | 115 |
| `Builds/BomRenderer-EditorDeploy-Simulcast480-20261123.zip` | 38759178 | 234 |

SHA256 Linux: `0a5316d7ca02c7dcd187f75088b40e3e6b9e17e070bef60fe99206aa8febbf92`.

SHA256 Tools: `3703a87252cff6d3fb50a9bf0c25ce526eeb8acdb6abdf2cc0918785e60f8f01`.

SHA256 Editor: `b567ecc1a93ed884cfc7c436fa34e43eebd8fb57268cb070390fd6756ac1c5e0`.

Tools đã nằm trong ZIP Linux; ZIP Tools riêng chỉ dành cho đúng Player này.
ZIP Editor chứa giao diện Unity và worker SSH Windows, giải nén vào gốc project khi cần chuyển máy.
Các gói OneClick cũ vẫn được giữ để rollback; không trộn tools giữa hai release.

## Thay đổi

- `LiveKitPublisher.Simulcast.cs`, build scene processor và `stream-profile.json`: ABI v2,
  1920×1080/6500,1280×720/2500,854×480/1000, mục tiêu60FPS; target bitrate còn tùy congestion control.
- Native `patch-exact-480.py`, `bom_simulcast.rs`: giữ policyABI1/simulcastABI2, bổ sung exact480 contract,
  xử lý rủi ro làm tròn width853 ở signaling/codec settings trước adapter hiện có.
- `Native/Source`, `materialize-source.py`, builder/verifier/manifest: đủ source pinned + protocol/libyuv,
  checksum, tự build và xác minh trên VM trước khi chạy. Không hạ ABI, không fallback software/single-layer.
- `bom_pipeline.rs`, `patch-pipeline.py`, `LiveKitPublisher.NativeMetrics.cs`: số đo chuyển màu/dispatch riêng,
  không thêm queue, GPU wait hoặc thay ownership frame buffers. Pipeline vẫn có GPU→CPU và CUDA upload.
- Statistics, deployment health/CLI và Editor: trạng thái từng lớp, kiểm tra RID thực tế cùng batch/SID/epoch,
  kích thước chính xác, encoded/sent delta tăng, encoder NVIDIA và hardware=true.
- Summary báo riêng cửa sổ encode/outbound0FPS, inactive, upstream0FPS và các metric mới.
  Quét credential kiểm tra UTF8/UTF16, không nhận nhầm URL endpoint công khai là token.

Không sửa gameplay, VFX, shader, HUD, animation, Socket.IO, room/identity/track hoặc audio trong đợt này.
Setup chuyển public video config sang profile mới một lần, giữ credential/display/audio; lần sau giữ bitrate tùy chỉnh.

## Kiểm thử local

- 63 tests Python3.10: PASS; gồm source archive thật, patch idempotence, profile migration, per-layer evidence,
  negative cases360p/853width/software/stale batch/thiếu RID, ABI/deployment guards và rollback mô phỏng.
- 2101 assertion .NET và kiểm tra telemetry: PASS.
- Unity: compile và Linux Player build PASS; mode policy12, bounded readback38, streaming147,
  profile15/HUD124 và deployment24 checks PASS. Đây là offline handles/config/GPU Editor Windows.
- Worker Windows build PASS; SSH/SFTP localhost với fingerprint/auth/upload/SHA PASS.
  GPU/setup/activation phía server trong test là mô phỏng.
- Cú pháp20 shell script, checksum28 native files,93 source tools khớp gói, CRC/manifest/Unix permissions PASS.
- Quét JWT và credential cấu hình local trong artifact PASS; không in/copy credential vào bản phát hành.

Báo cáo trong `Logs/Simulcast480-20261123`: `local-validation.json`, `native-patch-validation.json`,
`final-package-checks.json`, `package-validation.json`, các kết quả Unity và danh sách file thay đổi.
Không có phép đo FPS trước/sau trên VM cho bản mới.

## Phần phải làm trên VM

Gói vẫn chứa FFI bootstrap SHA `b0e3b91dcf42b486045b6acca4863b132e3c4d114d5701b5759c7661c04ea1eb`.
Manifest ghi `setupBuildRequired=true`. Không có native binary tương thích policy mới đã được kiểm chứng local;
không chép bootstrap đè lên plugin đang chạy. Dùng staging của **Tools → BOM Renderer → Deploy to VPS**.
Setup tái dùng candidate chỉ khi đủ ABI/dependency/session/exact480 checks; nếu không sẽ build từ source bundled.
Native Linux compilation, ba encoder hoạt động đồng thời, low854×480 thực tế và FE60FPS vẫn chưa xác minh.

Hướng dẫn build/deploy, lệnh đo60s, bằng chứng từng RID, phân tích FPS0 và rollback:
[BOM_SIMULCAST480_20261123.md](BOM_SIMULCAST480_20261123.md).
Luồng SSH/staging/activation: [BOM_ONE_CLICK_DEPLOY.md](BOM_ONE_CLICK_DEPLOY.md).

Chỉ nghiệm thu khi ba RID khác nhau có frame H264 NVENC đang encode/gửi trong cùng một cửa sổ đo,
đúng1080/720/480, và trình duyệt có decoded/rendered FPS đo riêng. ABI hoặc probe ba session không đủ.
