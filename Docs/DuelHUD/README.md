# HUD đối kháng trong BattleScene

Hai võ sĩ có chân dung, tên, HP hiện tại/tối đa, năng lượng ultimate và kết quả riêng. Thanh HP của mỗi người bắt đầu ở phía chân dung. Màu đồng nhận diện P1, màu lam nhận diện P2. Khi HP xuống còn 23% hoặc thấp hơn, thanh chuyển đỏ và viền chân dung nhấp nháy. Đồng hồ và kết quả nằm giữa mép trên để chừa vùng giao đấu cho hai nhân vật.

[![Hai võ sĩ trong BattleScene](02-full-health.jpg)](02-full-health.jpg)

## Dữ liệu hiển thị

| Thành phần | Nguồn và hành vi |
|---|---|
| Chân dung và tên | Lấy ID từ ngoại hình nhân vật đang dùng và tra trong `BattleCharacterCatalog`. Đổi nhân vật cập nhật ảnh, màu nhấn và tên sau khi đổi model thành công. |
| HP và sát thương | Chế độ local nhận `MemeBattleUI.UpdateHealth`. Chế độ BOM nhận `BomBattleState.Display` tại từng điểm tiếp xúc của animation. Giá trị BOM dùng đơn vị 1/100 HP. Phần tô và con số đổi ngay. Phần màu sáng giữ vị trí HP cũ một nhịp rồi thu lại. Hồi máu có dải xanh và số cộng. |
| Năng lượng | Thanh nhỏ và con số dùng `Energy / Threshold` của từng võ sĩ. `Level` nằm cạnh nhãn ULT. HUD nội suy phần sáng khi tích năng lượng và phát xung khi đạt ngưỡng. |
| Sát thương ultimate | Ô `ULT DMG` hiện dấu gạch khi chưa có dữ liệu. Sau khi động tác ultimate bắt đầu thành công, `LAST ULT DMG` hiện tổng HP bị trừ trong kế hoạch đòn đánh do server gửi. Đòn trượt và phần lá chắn hấp thụ không cộng vào số này. Đây là tổng của action đã được chấp nhận, hiển thị từ lúc kích hoạt. |
| Đồng hồ | Trận local dùng thời hạn `closesAt`. Với BOM, `ELAPSED` tính từ sự kiện bắt đầu trận đã quan sát. Khi có thời hạn cứu, `RESCUE` đếm ngược tới mốc server. Kết nối vào giữa trận có thời điểm bắt đầu chưa xác định sẽ hiển thị dấu gạch. |
| Kết quả | Hai dấu cạnh đồng hồ phản ánh kết quả hai phía của lượt đấu hiện tại. `VICTORY` và `DEFEAT` theo bên thắng trong sự kiện kết thúc. `PERFECT` cần có đủ lịch sử từ đầu trận, HP đầy và chưa từng mất máu. Chữa đầy HP giữa trận vẫn ghi nhận lần trúng đòn trước đó. |

## Tài sản và kiến trúc

- Prefab [Fighting Game HUD](../../Assets/UI/DuelHUD/Fighting%20Game%20HUD.prefab) được gắn vào GameManager của [BattleScene](../../Assets/Scenes/BattleScene.unity). Hai bảng đối xứng và cụm đồng hồ dùng uGUI, TextMeshPro và URP. Canvas dùng mốc thiết kế 1920 × 1080, neo theo góc và giữ tỉ lệ chân dung.
- Sáu [chân dung](../../Assets/UI/DuelHUD/Portraits) được render từ model của Mankey, Meme, Cash Monkey, Neon Nutcase, Cash Cat và Ninja Cat. Hai font SDF dùng lại Impact và Play Bold của bộ UI trong dự án. Hình bóng, vật liệu và camera của gameplay vẫn do hệ thống chiến đấu quản lý.
- Bộ [đồ họa HUD](../../Assets/UI/DuelHUD/Art) gồm khung kim loại gọt góc, nền ảnh, mặt kính, bảng thông số, đồng hồ và shader thanh đo. [Sprite Atlas](../../Assets/UI/DuelHUD/Duel.spriteatlas) gom 18 sprite khung và hình nhân vật. Đã bật chế độ đóng atlas của Unity trong cấu hình dự án và xác nhận Unity đóng cả 18 sprite vào hai trang texture. Tham khảo ánh viền lạnh của [Tekken 8](https://tekken.com/) và cách tách hiệu ứng ra khỏi hình bóng võ sĩ trong [MARVEL Tōkon](https://www.playstation.com/en-us/games/marvel-tokon-fighting-souls/).
- [DuelHud](../../Assets/UI/DuelHUD/Runtime/DuelHud.cs) quản lý hai bên, đồng hồ và kết quả. [DuelFighterHud](../../Assets/UI/DuelHUD/Runtime/DuelFighterHud.cs) quản lý danh tính, máu, năng lượng và các phản hồi như rung khi trúng đòn, hồi máu, ánh sáng khi vào trận và chiến thắng. [DuelGauge](../../Assets/UI/DuelHUD/Runtime/DuelGauge.cs) gửi mức tô, vệt HP trễ và cường độ xung qua vertex của một quad.
- Các điểm nối gồm `GameManager`, `GameManager.Bom`, `GameManager.BomAction`, `MemeBattleUI`, `RoundManager`, `BomArenaHud` và `BomSkillEffects`. Hệ thống hiệu ứng và trạng thái chiến đấu hiện có tiếp tục cung cấp thông báo, hiệu ứng trên nhân vật và hoạt ảnh va chạm.
- Mỗi bên tái sử dụng ba nhãn số nổi. Các thanh dùng chung một material. Một vòng cập nhật điều khiển chuyển động cả HUD, còn tên, HP, khiên, mức năng lượng và kết quả được cập nhật khi nguồn dữ liệu thay đổi. Đồng hồ chỉ đổi chữ khi đổi giây.

## Kiểm chứng trong Play Mode

Unity 6000.4.0f1, Linux, GeForce RTX 4090. Bộ kiểm tra mở bản sao của BattleScene, phát lại các gói sự kiện qua bộ nhận BOM và để các animation thực phát điểm tiếp xúc. Ảnh ghi trực tiếp từ camera gameplay, gồm Canvas HUD. Chế độ local được chạy riêng với đổi võ sĩ, đòn đánh thật và đồng hồ theo thời hạn.

| Trạng thái | Dấu hiệu đã kiểm tra |
|---|---|
| [01 · Đang giao đấu](01-normal.jpg) | Tên và chân dung đúng phía, đồng hồ hoạt động, lượt 02 hiển thị. |
| [02 · Hai bên đầy máu](02-full-health.jpg) | Hai bên đều có 1.000/1.000 HP. |
| [03 · P1 trúng đòn](03-p1-hit.jpg) | Đòn của P2 hạ HP bên trái. Thanh bên phải vẫn đầy. |
| [04 · P2 trúng đòn](04-p2-hit.jpg) | Đòn của P1 hạ HP bên phải. P1 vẫn có 740 HP. |
| [05 · Nguy kịch](05-critical.jpg) | P2 còn 190/1.000 HP. Màu thanh, khung chân dung và cảnh báo cùng đổi. |
| [06 · Tích năng lượng](06-partial-charge.jpg) | P1 có 62/100, P2 có 37/100. Ô sát thương vẫn chờ dữ liệu. |
| [07 · Đầy năng lượng](07-ultimate-ready.jpg) | P1 đạt 100/100 và xuất hiện tín hiệu sẵn sàng. |
| [08 · Kích hoạt ultimate](08-ultimate-activation.jpg) | Action ultimate được chấp nhận. Ô sát thương của P1 hiển thị 120 HP. |
| [09 · Kết thúc](09-victory.jpg) | Sự kiện kết thúc xác định P1 thắng, P2 thua và đồng hồ chuyển sang FT. |
| [Hồi máu](healing.jpg) | Sau đòn ultimate, sự kiện hồi máu tăng P1 từ 740 lên 800 HP. |
| [Giao đấu local](local-selection-and-hit.jpg) | Đổi P2 thành Cash Cat. Ảnh và tên cập nhật, đồng hồ đếm ngược, đòn của P1 trừ máu P2. |

Đã kiểm tra thêm một chiến thắng hoàn hảo khi quan sát trận từ đầu và một lần kết nối lại giữa trận. Chỉ trường hợp đầu tiên hiện PERFECT.

| Bố cục đã render | Kết quả |
|---|---|
| [1920 × 1080 · 16:9](layout-1920x1080.jpg) | Hai thẻ cách mép ngang khoảng 1,25%. |
| [1920 × 1200 · 16:10](layout-1920x1200.jpg) | Thẻ bám mép trên, có thêm không gian theo chiều cao. |
| [2520 × 1080 · 21:9](layout-2520x1080.jpg) | Hai thẻ đi ra hai góc, để trống vùng giữa rộng hơn. |
| [3840 × 2160 · 4K](layout-3840x2160.jpg) | Bố cục giữ tỉ lệ so với 1080p, chân dung vuông và chữ SDF được render ở kích thước đích. |

## Phạm vi đã xác nhận

Server hiện cung cấp sát thương của action ultimate sau khi chấp nhận và kết quả một lượt đấu. Dự báo sát thương trước khi kích hoạt và tỉ số chuỗi best-of cần thêm dữ liệu gameplay. Chế độ tập local hiện chưa phát số năng lượng cho các đòn tập. Kiểm thử sử dụng Play Mode cùng dữ liệu phát lại trên máy, chưa đo hiệu năng hoặc độ trễ của bản WebGL, thiết bị di động hay luồng LiveKit trực tuyến.

Trong lúc mở bản sao dự án, trình lập chỉ mục Quick Search của Unity Editor ghi một ngoại lệ trong `UnityEditor.Search.SearchDatabase`. Hai lượt kiểm tra gameplay vẫn chạy đến hết.
