# Kiểm tra video Unity ngay trên máy Windows

Chạy LiveKit Server thật và trang xem video trên máy của bạn. Chưa cần tích hợp FE/BE cho LiveKit.
Không sửa GameManager, WebSocket, camera hoặc tự điền thông tin vào scene Unity.

## Cách chạy

Trong terminal PowerShell tại `D:\Unity\ZeroSpace`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\LiveKitViewer\Start-LocalTest.ps1
```

Hoặc trong Unity ngoài Play Mode, chọn **Tools → Streaming → Start Local LiveKit Test (Windows)**.

Lần đầu script tải LiveKit Server Windows x64 v1.13.11 từ GitHub chính thức và SDK trình duyệt v2.23.0.
Các file tải về nằm trong `Temp/LiveKitViewer`, không đưa vào game/build.
Script mở `http://127.0.0.1:8765` và cấp token có hạn 2 giờ cho phiên test local.

1. Giữ terminal đang chạy và mở trang viewer.
2. Mở `BattleScene` trong Unity. Chọn `LiveKitPublisher`.
   Nếu chưa có, dùng **Tools → Streaming → Add LiveKit Publisher to Active Scene**.
3. Copy Server Url, Room Name và token Unity từ trang viewer vào Inspector.
   Để `Token Endpoint` trống, bật `Auto Connect`. Nếu đang dùng biến môi trường LIVEKIT_*,
   tắt `Read Environment Variables` trong lần thử local để chúng không ghi đè cấu hình vừa nhập.
4. Lưu scene, mở lại `LoadingScene`, nhấn Play theo luồng game hiện có và giữ Game View hiển thị.
5. Trên viewer, nhấn **Kết nối xem**. URL/token người xem đã được điền tự động.
6. Khi Unity vào trận và publish, viewer phải có video cùng bộ đếm khung hình tăng.

Trang viewer vào phòng trước Unity cũng được: nó chờ track `battle-camera` xuất hiện.
Mỗi tab viewer nhận identity riêng, nên có thể mở tab thứ hai sau vài giây để kiểm tra người vào muộn.
Nhấn Ctrl+C ở terminal để dừng trang viewer và LiveKit Server do script khởi chạy.
Nếu mở lại script sau khi token hết hạn, copy token mới vào Unity rồi kết nối lại.

Có thể chọn tên room khác bằng `-RoomName battle_1001`, hoặc cổng viewer khác bằng `-ViewerPort 8766`.
Script báo lỗi nếu cổng 7880 đã có process khác sử dụng; không dừng server của bạn.

## Giới hạn kiểm tra

- “Đã vào phòng” chỉ xác nhận WebRTC/signaling đã kết nối, chưa xác nhận Unity gửi khung hình.
- Chỉ khi video hiển thị và bộ đếm tăng mới xác nhận viewer đang nhận hình.
- Game vẫn cần luồng Backend hiện có để LoadingScene chuyển sang scene trận đấu.
  Công cụ này không tự tạo dữ liệu trận đấu hoặc bypass logic Loading/GameManager.
- Bài thử local kiểm tra Unity → LiveKit trên máy → trình duyệt. Chưa xác minh firewall/TLS/băng thông của VPS.
- Các credential `devkey`/`secret` là credential công khai của LiveKit `--dev`, chỉ dùng cho server test local.
  Không đặt API secret vào Unity. Không dùng cấu hình dev này cho VPS production.
- Token chỉ được truyền qua HTTP loopback tới trang test; không được lưu vào localStorage hoặc file cấu hình.
  Nếu bạn lưu JWT thử nghiệm vào scene, xóa nó khi kết thúc thử trước khi chia sẻ/commit scene.

## Dùng với LiveKit VPS thật

Chạy viewer riêng:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\Tools\LiveKitViewer\Start-Viewer.ps1
```

Điền URL LiveKit VPS và token subscriber thật. Unity dùng token publisher riêng, grant cùng room.
Chế độ này không cần endpoint Backend nếu đã có token hợp lệ; viewer không yêu cầu API secret.

Tài liệu chính thức:

- [LiveKit chạy local và chế độ dev](https://docs.livekit.io/transport/self-hosting/local/)
- [LiveKit JS SDK và browser bundle](https://docs.livekit.io/reference/client-sdk-js/)
- [LiveKit access tokens](https://docs.livekit.io/frontends/reference/tokens-grants/)
