# BOM Arena V4 — cấu hình và kiểm tra Unity renderer

> Từ 2026-11-11: hệ thống mới dùng 10 weaponId, random pool và chia tổng HP/Block cho contact thực tế.
> Số hit BE không cần khớp clip. Các quy tắc khớp hit count bên dưới là bản ghi cũ.
> Bản rà soát 2026-11-11: slot 6 tay không, slot 7 GreatSword_Animset theo chỉnh sửa người dùng;
> slot 8 Heavy_6 pack Frank. Dùng thanh HP cũ, chỉ thêm text thông tin; phần mô tả HUD thay thế bên dưới là cũ.
> Hiệu ứng phụ hiện là nhãn text dưới thanh HP: đỏ cho debuff, xanh lá cho buff, kèm số lượt còn lại.
> Đã bỏ status aura/particle và nhãn trạng thái trên nhân vật.
> Xem [BOM_WEAPON_PROTOCOL.md](BOM_WEAPON_PROTOCOL.md) và [BOM_RENDERER_DEPLOY.md](BOM_RENDERER_DEPLOY.md).
> Bảng slot/animation cố định và giới hạn badge-only bên dưới là bản ghi của tích hợp 2026-11-09.

Cập nhật 2026-11-09. Hợp đồng được đối chiếu với `D:/Dowload_D/UNITY_INTEGRATION.md` do người dùng cung cấp.
Repo BE được chỉ định là `https://github.com/eragondr/BOM-BE-WEB/`; truy cập GitHub từ môi trường này trả 404.
Không suy đoán implementation BE ngoài tài liệu; các phản hồi production đã kiểm tra được ghi riêng bên dưới.

## Cấu hình đã áp dụng

- Socket.IO: `https://bom.0space.ai`, path `/socket.io`, Engine.IO v4, transport websocket.
- Auth: `{ clientType: "UNITY_RENDERER", serviceToken: <renderer token runtime> }`.
- Subscribe: `meme_battle_subscribe` với `{ matchId: "current", afterSequence, role: "RENDERER" }`.
- Bỏ luồng tự phát `meme_battle_start` trong BOM mode; BE/admin mở trận, Unity chỉ diễn.
- LiveKit Token Endpoint: `https://bom.0space.ai/api/livekit/publisher-token`.
- LiveKit room cố định: `bom-arena-live`; identity mặc định `unity-bom-arena-live`.
- LiveKit URL và JWT để trống trong cấu hình runtime, lấy từ response endpoint.
- Track `battle-camera`, camera video, 1280×960, tối đa 60 FPS, 2000 kbps, VP8, không simulcast.
  Các tham số hình ảnh vẫn chỉnh tại LiveKitPublisher Inspector. Giữ Flip Video Vertically theo máy đã kiểm tra.
- Chưa publish audio. Trận kế tiếp dùng cùng Unity process/scene và cùng room/luồng LiveKit.

## Chạy trên máy hiện tại

1. Đợi Unity import/compile hoàn tất.
2. Dừng Play nếu đang chạy, mở `Assets/Scenes/LoadingScene.unity`, nhấn Play.
3. File `BomRenderer.local.json` tại gốc project đã được tạo với credential người dùng cung cấp.
   File này nằm ngoài Assets và được `.gitignore` bỏ qua; không in credential vào log hoặc tài liệu.
4. Khi socket kết nối, LoadingScene chuyển vào BattleScene ngay cả lúc chưa có trận để render màn chờ.
5. Sau snapshot `renderer: YOU`, publisher tự lấy token LiveKit rồi kết nối nếu endpoint sẵn sàng.
   `OTHER` không được gửi nhịp animation hoặc publish video; chỉ chạy một renderer.
6. BE/admin mở trận như bình thường; không cần FE khởi chạy Unity hoặc gửi requestId theo luật cũ.
7. Web `/live` dùng token subscriber do BE/FE đã triển khai; nhận track của publisher ở trên.

Inspector scene có thể vẫn chứa cấu hình test cũ. Trong BOM mode, URL/socket token và cấu hình kết nối
LiveKit được ghi đè lúc chạy; không cần chép renderer credential vào Inspector.
Không chỉnh/sửa lưu scene bằng tool trong lần tích hợp này.

## Bản build và biến môi trường

Build Windows/Linux Standalone, scene đầu tiên là LoadingScene, có GPU và AsyncGPUReadback.
Không chạy WebGL hoặc `-nographics` cho renderer. Không thay build target hiện tại của Editor tự động.

Copy `BomRenderer.example.json` thành `BomRenderer.local.json` cạnh executable rồi điền renderer token thật.
Hoặc cấu hình runtime bằng env, không cần file:

```text
BOM_RENDERER_MODE=1
BOM_SOCKET_URL=https://bom.0space.ai
BOM_RENDERER_TOKEN=<credential thực tế>
LIVEKIT_TOKEN_ENDPOINT=https://bom.0space.ai/api/livekit/publisher-token
```

`RENDERER_TOKEN` được chấp nhận nếu không có `BOM_RENDERER_TOKEN`.
`BOM_RENDERER_CONFIG` chỉ định đường dẫn file cấu hình khác nếu cần.
Trong BOM mode, cùng renderer token được dùng cho Socket.IO auth và LiveKit Authorization Bearer.
Room/identity được cố định đúng hợp đồng; không dùng LIVEKIT_ROOM hoặc JWT test để đổi room production.
Nếu muốn test luồng cũ/local LiveKit riêng, đặt `BOM_RENDERER_MODE=0` hoặc `enabled: false` trong file local.
Lưu biến môi trường mới yêu cầu khởi động lại Editor nếu được thiết lập sau khi Editor đã chạy.

## Event V4, snapshot và phục hồi

- `BomEventInbox` sắp sequence trong từng match, bỏ trùng eventId/sequence, yêu cầu snapshot khi thiếu sequence.
- Cursor để subscribe lại được cập nhật sau khi message giao cho GameManager thành công.
- Snapshot là checkpoint hiện tại: dựng từ shownHp/shownBlock, không diễn lại ACTION_STARTED trong lịch sử
  có sequence ≤ latestSequence của snapshot. Event mới hơn checkpoint vẫn được giữ lại.
- Khi snapshot có action đang chạy, dùng cách fast-forward tại §4.3: về tư thế chờ và báo animation_ended
  với finalHitIndex bằng chiều dài hitTimeline, chỉ khi renderer YOU. Không replay trận từ đầu.
- `meme_battle_state` chỉ cập nhật Ultimate, rescuesLeft, status và lệch giờ server; không ghi đè HP theo hp thật.
- MATCH_CREATED reset presentation và animation cho trận mới, không reload scene, không đổi room LiveKit.
- ACTION_STARTED dùng bảng 10 slot và Ultimate riêng trong GameManager Inspector.
- Khi tiếp xúc, lấy hpLoss/blockLoss/miss từ hitTimeline, dự đoán thanh video ngay và gửi hit_frame.
- PRESENTATION_DELTA sửa về số tuyệt đối server; vẫn giữ phần hit local mới hơn chưa được server xác nhận.
- animation_ended chỉ gửi sau khi cả attacker/receiver hoàn thành, kể cả hồi tư thế.
- near_turn_end gửi tối đa một lần cho finalOfTurn, theo thời gian motion/recovery còn lại khoảng một giây.
- ACTION_ENDED/TIMEOUT cắt action; HP bằng 0 không tự quyết định ngã hoặc KO.
- DYING_STARTED giữ pose ngã, REVIVED phục hồi, MATCH_ENDED diễn KO/winner hoặc về chờ nếu cancelled.
- Hiệu ứng/heal/block/Ultimate và event lạ được xử lý theo contract; không tự tính damage, xác suất hoặc luật.

## HUD và hiệu ứng

- HUD video riêng: Fighter A/B, HP (centi / 100), Block, Ultimate/level, số lượt cứu, trạng thái và hấp hối.
- HP/Block đổi tại clock va chạm của playback hiện có. Local prediction không thay đổi state server.
- Các panel debug, selector, round/timer/multiplier/votes và speech bubble luật cũ bị ẩn runtime trong BOM mode.
- Dải dưới ~15% không đặt HUD quan trọng, để web phủ LIVE/countdown/RESCUE.
- Hiệu ứng 10 skill hiện có badge màu/chuyển động ở đầu nhân vật và trạng thái trên HUD; MISS và CRITICAL! riêng.
- Giữ weapon trails/contact VFX đang có. Chưa bổ sung asset particle chuyên biệt cho độc/hút máu/vỡ khiên,
  icon artwork trạng thái hoặc animation né riêng cho từng miss; đây là giới hạn mỹ thuật của bản tích hợp.
- Đứng dậy sau REVIVED hiện dùng ResetCombat về idle; tư thế hấp hối dùng frame cuối reaction hiện có.
  Chưa có một animation hồi sinh riêng được xác nhận trong scene.

## Bảng animation cần BE khớp cấu hình

Menu: **Tools → Streaming → BOM → Validate and Export Animation Mapping** (ngoài Play).
Menu dùng preview scene, không sửa/lưu scene thật; xuất `Temp/BomAnimationMapping.json`.
Bảng export chứa tên animation thực tế, số hit, thời điểm chạm, thời lượng motion và clip recovery của cả A/B.

| Slot | Skill web | Animation Unity |
| --- | --- | --- |
| 0 | Twin Blades | Heavy_8 |
| 1 | Battle Axe | Heavy_2 |
| 2 | Spear | Heavy_7 |
| 3 | Crossfire | combo_02 |
| 4 | Katana | Heavy_Katana |
| 5 | Dagger | Heavy_Assassin |
| 6 | Power Punch | Vol10_CmnAtemi |
| 7 | Grapple | Light_GSWING |
| 8 | Great Sword | Heavy_6 |
| 9 | Sword & Shield | Heavy_5 |
| Ultimate | Ultimate | Heavy_Eragon_Standing |

BE cần đặt Animation hits khớp export; timeout phải bao gồm approach, motion, impact hold và recovery.
Nếu hit count khác, Unity log `HIT_COUNT_MISMATCH` và chờ server deadline/resync;
không bịa thêm lần chạm hoặc chia damage để che cấu hình sai. Bảng map chỉnh được tại GameManager Inspector.

## Kết quả kiểm tra đã chạy

- C# runtime và Editor được kiểm tra bằng compiler/references thật của Unity 6000.4.0f1, không có lỗi C#.
- 17 assertion logic pass: thứ tự/gap/duplicate/đổi match/checkpoint, prediction HP và xác nhận hit chậm,
  MISS không trừ HP, periodic state không nhảy HP lên trước, snapshot dùng shown values, zero HP chưa KO.
- Test WebSocket thật vào production: Engine.IO handshake OK, renderer auth OK, subscribe current nhận snapshot
  `renderer: YOU` cho trận đã ENDED. Test đã đóng kết nối, không gửi hit_frame/near_turn_end/animation_ended,
  không mở hay thay đổi kết quả trận.
- Token Endpoint thật trả **503 STREAM_UNAVAILABLE**. Cần BE/vận hành bật LiveKit và cung cấp server_url/JWT hợp lệ.
  Không hardcode URL LiveKit dự kiến. Không báo đã Connected/Publishing khi endpoint chưa cấp token.
- HTTP 400/401/403/404 khi lấy token dừng retry; 429 tôn trọng retry-after dạng số giây (giới hạn 180s),
  lỗi mạng/503 dùng backoff và số lần thử giới hạn theo publisher.
- Chưa xác minh một trận production đầy đủ qua Unity và video web trên VPS; chưa chạy full player build.
- Export số hit/thời lượng bằng asset thật chưa hoàn tất trong phiên Editor đang import/reload.
  Chạy menu export sau khi Unity import xong; xem [nhật ký kiểm tra](BOM_RENDERER_VALIDATION.txt).

## Nghiệm thu khi LiveKit đã được bật

1. Play từ LoadingScene, kiểm tra log [BOM] snapshot renderer=YOU và [LiveKitPublisher] Connected/Publishing.
2. Vào `/live`, kiểm tra đúng chiều video, chữ rõ, frame tăng; không xin webcam/mic.
3. Mở trận từ BE/admin, khớp bảng hit/timeout trước; không có TIMEOUT khi animation chạy bình thường.
4. So sánh HP/Block sau từng hit, thử multi-hit, MISS, heal và effect tick xen giữa các hit.
5. Thử hấp hối → hồi sinh → KO; không KO sớm tại hit giữa đòn, không tự gửi thêm attack sau kết thúc.
6. Thử Ultimate rồi Attack cùng phe và trận kế tiếp; LiveKit giữ nguyên room/session khi không mất mạng.
7. Ngắt mạng 30 giây rồi nối lại: snapshot đúng state hiện tại, không replay trận cũ hoặc nhân đôi track.
8. Mở viewer thứ hai từ mạng khác: cùng trận đang diễn ra, không tạo thêm Unity renderer.
