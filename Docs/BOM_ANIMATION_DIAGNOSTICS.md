# Chẩn đoán animation không chạy — 2026-11-11

Đã kiểm tra log người dùng và subscribe BE ở chế độ chỉ đọc: không xin role renderer,
không tạo trận và không gửi hit_frame/near_turn_end/animation_ended.

## Kết quả phiên trong log

- Unity kết nối và nhận match `m_mwc95j41_2bf7e4b7`, snapshot sequence 98.
- Lịch sử BE có 10 TURN_STARTED, 10 ACTION_STARTED, 10 ACTION_ENDED và 1 MATCH_ENDED.
- Event cuối là MATCH_ENDED tại sequence 98. Cả 10 ACTION_ENDED có reason TIMEOUT.
- Unity đã vào ở checkpoint kết thúc; không diễn lại các ACTION_STARTED trước checkpoint theo §4.3.
- Một lần subscribe current riêng còn nhận trận mới đang RUNNING, lượt 7, với 7 ACTION_STARTED.
  Vì vậy không có bằng chứng BE thiếu dữ liệu từng lượt/lệnh đánh.

Các kết nối kiểm tra không xin role; renderer=NONE trong kết quả probe là vai trò của chính probe,
không khẳng định Unity có hay không đang giữ vai renderer của trận đó.

## Thay đổi chẩn đoán

- Snapshot log thêm status, turnNo và actionId.
- Log [BOM RX] cho các event trận/lượt/đòn chính ở đầu vào socket.
- Log Apply ACTION_STARTED tại GameManager; giữ log Damage plan sau khi thực sự gọi ExecuteAttack thành công.
- Log Animation completed sau đủ contact và cả hai nhân vật hoàn tất recovery.
- Log [BOM TX] khi animation_ended đã được emit, không giả định server đã xác nhận.
- Log Presentation waiting nếu bị chặn do loading, startup, socket binding, fault hoặc timeScale=0.
- Các phép chọn animation trong preview validation không còn in Selected như một đòn đang chạy thật.
- Canvas HUD tìm từ các widget HP đã gắn nếu UI manager không nằm dưới Canvas.
  Không thay thanh HP hay tạo panel mới để khắc phục cảnh báo thiếu Canvas.

## Chạy test live

1. Dừng Play và đợi Unity compile. Clear Console, lọc theo BOM.
2. Play LoadingScene, chờ Connected và snapshot renderer=YOU.
3. Giữ Unity chạy. Tạo/start trận mới ở BE/admin và để BE phát lệnh đánh/Auto.
4. Đối chiếu chuỗi:

```text
[BOM RX] MATCH_CREATED
[BOM RX] ACTION_STARTED
[BOM] Apply ACTION_STARTED
[BOM] Selected slot=...
[BOM] Damage plan animation=... serverHits=... visualHits=...
[BOM] Animation completed
[BOM TX] animation_ended emitted
```

- Chỉ thấy snapshot ENDED: chờ hoặc mở trận mới; không replay trận cũ.
- Không có RX ACTION_STARTED trong trận mới: kiểm tra phát event/subscribe/connection phía BE.
- Có RX nhưng không Apply: kiểm tra sequence/gap, matchId, Presentation waiting và fault.
- Có Apply nhưng không Damage plan: xem lỗi actor/target, weapon pool, deadline hoặc ExecuteAttack.
- Có Damage plan nhưng không completed: xem nguồn clock, pause/timeScale, recovery và deadline.

Các log cho thấy giai đoạn xử lý. Chưa xác nhận một trận BE đầy đủ chạy animation sau thay đổi này.

Kiểm tra sau sửa: C# runtime compile với references thật của Unity thành công; 2.095 assertion logic pass.
Preview validation đang được giữ ngoài Play mode; phiên này Editor đang Play nên kiểm tra preview mới đã SKIP,
không tự dừng game. Hai scene nguồn LoadingScene/BattleScene giữ nguyên hash.
