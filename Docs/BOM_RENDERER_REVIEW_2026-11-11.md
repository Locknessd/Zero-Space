# Rà soát tích hợp BOM renderer — 2026-11-11

Đã đọc lại toàn bộ 649 dòng `D:/Dowload_D/UNITY_INTEGRATION.md` đang có trên máy.
SHA256: `CBE5B078EFB3B6FD7A01A1EE4043AC06D7CF7FD9B064F7C1F37BA7A63B057FFF`.
Đối chiếu với code runtime, cấu hình LoadingScene/BattleScene và asset animation/weapon thực tế.

## Hai chỉnh sửa người dùng ưu tiên hơn tài liệu

- Số hit BE không cần khớp clip: cộng tổng hpLoss/blockLoss rồi chia đều cho contact thật, bảo toàn centi.
- Slot 6 tay không. Slot 7 dùng đại kiếm từ GreatSword_Animset, thay biểu diễn Grapple trong bảng web hiện tại.

Không đổi tính toán damage, effect, lượt, Auto, cứu/hồi sinh hay kết quả trận do BE quyết định.

## Bảng slot dùng để diễn

| Slot BE | Biểu diễn | Pool nội bộ | Asset/move tiêu biểu |
| --- | --- | --- | --- |
| 0 | Song kiếm | DualSwords | Heavy_8 |
| 1 | Rìu lớn | HeavyAxe | Heavy_2 |
| 2 | Giáo | Spear | Heavy_7 |
| 3 | Combo súng kiếm | GunSword | combo_01/02/03 |
| 4 | Katana | Katana | Heavy_Katana, Samurai_Execution01/10 |
| 5 | Kiếm sát thủ | AssassinSword | Heavy_Assassin |
| 6 | Tay không | None | Light/Atemi/throw/SlapFace không vũ khí |
| 7 | Đại kiếm pack riêng | ExecutionGreatsword | GreatSword_Animset; 4 variant |
| 8 | Đại kiếm pack Frank | FrankGreatsword | Heavy_6 |
| 9 | Kiếm + khiên | SwordShield | Heavy_5 |

Slot khác pool/weapon ID. Khi payload có slot, ánh xạ slot mặc định được ưu tiên.
Không đánh lại số enum weapon đã serialize vào asset. Ultimate tiếp tục dùng Heavy_Eragon_Standing riêng.
Prefix `Frank_GreatSword_Attack_*` thuộc tên adapter; vũ khí slot 7 thực tế là
`Assets/GreatSword_Animset/Model/Weapon/GreatSword_01.FBX`, không phải đại kiếm Heavy_6 của pack Frank.
Hiệu ứng slot 7 vẫn là dữ liệu server (mặc định ENERGY_DRAIN); BE/FE có thể đổi tên/icon Grapple cho khớp hình.

## UI

Giữ MemeBattleUI và các Slider HP hiện có, sprite, màu, hướng fill và RectTransform của thanh cũ.
Không tạo panel nền hay thanh HP/Block/Ultimate thay thế. Thêm text Block, Ultimate/level, rescues,
turn, trạng thái và hấp hối/KO. Các rage widget đang ẩn vẫn giữ trạng thái đó.
Tên phe và số HP dùng các Text có sẵn. Text HP nhận centi/100; tỷ lệ thanh vẫn dùng độ chính xác centi.

Binding `MemeBattleUIServer` cập nhật HP trực tiếp, không gọi ObserveHealth theo HP=0.
GameManager chỉ ra lệnh ngã/KO theo DYING_STARTED/MATCH_ENDED. Component UI gốc không bị thay class/GUID.

## Luồng và các chỗ đã sửa khi rà soát

| Phần | Hành vi đã đối chiếu/sửa |
| --- | --- |
| Auth/subscribe | UNITY_RENDERER, token runtime; current + RENDERER; không gửi meme_battle_start |
| Vai trò | Chỉ renderer YOU và socket còn nối được gửi ba tín hiệu; OTHER không publish |
| Slot | 6 → None, 7 → GreatSword_Animset; log ghi slot và pool để tránh nhầm ID |
| Chọn clip | Đúng pool, asset source hợp lệ, contact có thật, deadline đủ; không lọc theo số hit BE |
| Damage | Chia tổng HP/Block độc lập; rải phần dư centi; ACK không trừ hai lần; toàn MISS không trừ |
| hit_frame | Watermark BE floor(i*N/M); giữ index trong timeline server, không gửi contact index vượt N |
| near_turn_end | Gửi một lần cho finalOfTurn; ước lượng motion/recovery có tính playback rate và Time.timeScale |
| animation_ended | Chờ đủ contact và cả hai nhân vật hồi tư thế thành công; không xác nhận giả khi bị cắt |
| Snapshot | Dùng shownHp/shownBlock; hỗ trợ cả sides.X và dạng rút gọn; fast-forward action đang dở |
| Thứ tự event | Sequence liên tục, bỏ trùng, lấy bù gap, bỏ trận cũ và snapshot cũ tới muộn |
| State định kỳ | Cập nhật energy/level/rescues/status/turn; không ghi HP thật lên HP đang diễn |
| Effect | Theo payload/status.effects của BE; không suy ra luật skill từ vũ khí |
| Waiting | Reset cả model và thanh HP cũ; xóa kết quả/trạng thái trước đó |
| Kết thúc | Áp HP cuối, xóa prediction/countdown hấp hối; KO theo winner/reason từ BE |
| Trận kế | Reset combat, HUD/transient, VFX, pose; không cần nhập match ID hay reload scene |
| Stream | Giữ room bom-arena-live, token endpoint và publisher identity theo cấu hình đã có |

## Kiểm tra

- Managed runner đã pass 2.095 assertion về damage, slot, state và sequence.
- C# runtime và Editor validator được compile với references thật của project Unity 6000.4.0f1.
- Menu `Tools → Streaming → BOM → Validate Slot Mapping and Authored HUD` dùng preview scene,
  kiểm tra cả hai phe, source weapon của slot 7, thanh HP gốc, định dạng centi và không KO sớm.
  Đã chạy thực tế và pass 84 mục: giữ nguyên slider/layout/style, chỉ thêm 3 Text, không thêm Image/Slider,
  và HP 0 không tự kích hoạt KO. Đã export `Docs/BomWeapons/slots.json` cho cả hai phe.
  Kết quả cụ thể ghi tại `Temp/BomRendererReview.json`; file có thể bị Unity xóa khi khởi động lại.
- Preview validation không nhấn Play, không tạo trận BE, không gửi tín hiệu giả và không lưu scene nguồn.

Chưa xác nhận một trận BE đầy đủ sau lần sửa này. Chạy lại LoadingScene sau khi compile xong,
mở trận mới ở BE và thử riêng slot 6/7/8, combo nhiều hit, heal giữa đòn, hấp hối/hồi sinh và trận kế tiếp.
Khi test, HP=0 giữa đòn phải vẫn diễn tiếp; chỉ server được quyết định ngã/KO.

Chạy lại managed checks từ gốc project:

```powershell
dotnet run --project Tools/BomRenderer/Tests/BomDamageTests.csproj
```
