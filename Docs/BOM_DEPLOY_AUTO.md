# Một Linux build tự chọn GPU hoặc CPU

Từ cấu hình này, menu **Tools → Streaming → BOM → Build Linux Renderer (Auto GPU or CPU)**
chỉ tạo một thư mục output và một ZIP; không tự tạo thư mục `-CPU` nữa.
Cùng Unity Player, gameplay, animation, HUD/VFX, Socket.IO, LiveKit và audio.

Build mới đọc `Library/BomRendererNativeArtifact.json` để lấy FFI dual-mode prebuilt cùng report có SHA256 khớp.
Receipt chỉ lưu đường dẫn local, không commit Git. Pipeline kiểm tra NVENC compiled, software capability,
ABI2/480p và report load được trên Ubuntu sạch không CUDA trước khi copy thư viện vào output.
Thiếu hoặc sai receipt thì build dừng sớm; không phát hành lại FFI bootstrap.

`BOM_RENDERER_DEVICE=AUTO` trong renderer.env là lựa chọn mặc định:

| Máy chủ | Rendering | H.264 encoding |
|---|---|---|
| NVIDIA được expose và kiểm tra hardware thành công | NVIDIA OpenGL | NVENC_REQUIRED |
| Không có NVIDIA được expose | Mesa llvmpipe/Xvfb | OpenH264 SOFTWARE |

Chọn lúc setup, ghi GPU/CPU thực vào `BOM_RENDERER_VARIANT`, rồi start bằng launcher.
Không đổi backend khi đang đánh hoặc reconnect. Lỗi driver/GL/NVENC khi đã thấy NVIDIA được báo rõ;
muốn chủ động chạy CPU thì đặt `BOM_RENDERER_DEVICE=CPU`, stop/setup/start lại.
Không sửa token, room/track hoặc renderer ID để đổi thiết bị. `gpu1` chỉ là ID, không ép GPU mode.

Giữ ba lớp 1080p/720p/854×480, target 60 FPS, bitrate 6500/2500/1000 kbps.
CPU render/encode đều dùng CPU, nên không bảo đảm đạt 1080p60 trên VPS yếu.

Hướng dẫn private có lệnh PuTTY, token read-only, status/restart/log và rollback:
[DEPLOY-AUTO.md](../Deployment/DEPLOY-AUTO.md).
Runtime trên GPU VPS và CPU-only VPS vẫn **PENDING_VM_VALIDATION**.

Đợt chuyển này chỉ đổi Editor packaging, deployment scripts và native capability validation.
Có thể tái sử dụng Unity Player của v2026.12.04.1/v2026.12.04.2 và đóng gói lại với profile AUTO;
không cần compile lại game logic để đổi GPU/CPU. Release cũ giữ nguyên để rollback.
