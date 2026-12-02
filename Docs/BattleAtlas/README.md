# Sàn đấu và vũ khí trong BattleScene

Nhấn **Play** trong `Assets/Scenes/BattleScene.unity` để vào **Bureau of Bonk**. Nhấn **F6** trong cửa sổ Game để đi qua Tideworks, Meridian, CinderGate, Moonveil rồi quay về Bureau of Bonk. Có thể chọn sàn mở đầu bằng `GameManager → Battle Arena Selector → Opening Venue` hoặc dùng `-battleArena BonkBureau` trong bản chạy độc lập.

## Bureau of Bonk

Doge đeo kính một tròng làm thanh tra ở quầy bên trái. Pepe trực quầy duyệt hồ sơ bên phải. Máy đóng dấu hạ xuống, để lại dấu mực rồi chuyển tờ đơn. Hai áp phích in thạch bản đưa Donald Trump vào “The Deal Desk” và Shiba Inu vào “Much Order”. Mặt sàn terrazzo khảm đồng, cột đồng thau và mái vòm hình quạt tạo thành đại sảnh Art Deco.

[![Bureau of Bonk từ camera chiến đấu](BonkBureau.jpg)](BonkBureau.jpg)

Hai tượng được dựng bằng mesh riêng. Bộ áp phích và huy hiệu Doge dùng tranh tạo riêng cho map. Đã kiểm tra ánh sáng bake, 45 điểm lấy mẫu ánh sáng, mặt sàn ở 15 vị trí, một đòn heavy trong Play Mode và một đòn ultimate qua luồng sự kiện BOM.

[Góc rộng toàn đại sảnh](BonkBureau-Hall.jpg) · [Prefab sàn đấu](../../Assets/Rendering/BattleAtlas/Resources/BattleVenues/BonkBureau.prefab)

## Ba sàn mới

Ảnh bên trái dùng camera chiến đấu mặc định. Ảnh bên phải chụp cùng thời điểm từ góc rộng để nhìn được công trình phía sau hai đấu sĩ.

![Ba sàn đấu trong Unity Play Mode](Arenas.jpg)

| Sàn | Những chi tiết có thể xem trong trận |
| --- | --- |
| Meridian | Các vòng quay đồng tâm trên đài quan trắc, kính thiên văn hai bên đường đấu, vạch chia khắc trên sàn đá cẩm thạch và bầu trời Alps. |
| CinderGate | Hai tượng ngựa đồng phía trên cửa lò, nồi rót treo giữa giàn thép, váng xỉ nguội trên các luồng nóng chuyển động và tàn lửa. |
| Moonveil | Chuỗi cổng torii dẫn từ sân đá tới mặt nước, cầu cong, cửa giấy có khung gỗ, hai loại tán lá và những vệt phản chiếu gợn theo sóng. |

Mỗi sàn mang theo lightmap, 45 điểm lấy mẫu ánh sáng và cubemap phản xạ riêng. Bộ chọn chuyển cả môi trường và ánh sáng khi đổi sàn. Mỗi sàn có một mặt va chạm ở cao độ 0 cho hai nhân vật.

## Chín bộ vũ khí

Ảnh catalogue render từ mesh gốc với material đang dùng trong trận, dưới ánh sáng studio để thấy rõ hoa văn. Các vật trong cùng ô được căn riêng theo khung hình.

![Chín bộ skin trên mesh Unity](Arsenal.jpg)

Hai đại kiếm dùng hoa văn và màu phát sáng riêng. Súng Arcflash có dải báo năng lượng xanh, lưỡi đi kèm dùng ánh san hô. Rãnh sáng lướt dọc theo bề mặt khi cầm vũ khí. Vệt chém lấy màu từ lớp khảm trên vũ khí đang vung. Khi súng khai hỏa, vòng sáng mở ở đầu nòng theo cùng mốc với đường đạn. Game vẫn dùng các mesh, socket, đường đánh và mốc tiếp xúc đã có để đặt vũ khí.

![Vũ khí trong các đòn thực tế của BattleScene](Combat.jpg)

## Asset và tham khảo hình ảnh

- Ba ảnh toàn cảnh HDR chụp ngoài trời được lấy từ Poly Haven. [Lago d’Isola](https://polyhaven.com/a/lago_disola) · [Drackenstein Quarry](https://polyhaven.com/a/drackenstein_quarry) · [Rogland Moonlit Night](https://polyhaven.com/a/rogland_moonlit_night)
- Đá tảng và tượng ngựa dùng mesh quét cùng các bản đồ màu, pháp tuyến và vật liệu của nguồn. [Boulder 01](https://polyhaven.com/a/boulder_01) · [Horse Statue 01](https://polyhaven.com/a/horse_statue_01)
- Bề mặt gỗ và đá dùng bản quét PBR. [Japanese Cedar Planks](https://polyhaven.com/a/japanese_cedar_planks) · [Marble 01](https://polyhaven.com/a/marble_01) · [Rock Face 03](https://polyhaven.com/a/rock_face_03) · [Red Sandstone Tiles](https://polyhaven.com/a/red_sandstone_tiles) · [Japanese Stone Wall](https://polyhaven.com/a/japanese_stone_wall)
- Poly Haven phát hành các asset trên theo CC0. Kiến trúc đặc trưng của ba sàn, hoa văn vũ khí, cành lá và hiệu ứng bề mặt được dựng cho dự án này. [Giấy phép Poly Haven](https://polyhaven.com/license)
- Hai hướng tham khảo là sự tương phản giữa kim loại rèn, chất liệu bọc và ánh năng lượng trong *God of War Ragnarök*, cùng cách tổ chức cổng đền, cây và khoảng trống quanh nhân vật trong *Ghost of Tsushima*. [God of War Ragnarök](https://www.playstation.com/en-us/games/god-of-war-ragnarok/) · [Ghost of Tsushima](https://www.playstation.com/en-us/games/ghost-of-tsushima/)


## Kiểm tra trong Unity

Unity 6000.4.0f1, URP, Play Mode trên Linux với RTX 4090. Đã chạy đủ 16 đòn có vũ khí cho Mankey và 16 đòn tương ứng cho Pepe, đối chiếu 136 mốc tiếp xúc trên timeline. Mỗi đòn kiểm tra mesh và mọi ô material của vũ khí, khung dừng va chạm, việc hai đấu sĩ về trạng thái sẵn sàng, thời gian trở về 1 và ống kính camera trở về 42°. Cả ba combo súng của mỗi nhân vật đều phát sự kiện bắn.

| Đòn | Tiếp xúc của Mankey | Tiếp xúc của Pepe |
| --- | ---: | ---: |
| `Heavy_5` | 7 | 7 |
| `Heavy_6` | 4 | 4 |
| `Heavy_7` | 8 | 8 |
| `Heavy_2` | 4 | 4 |
| `Heavy_8` | 9 | 9 |
| `Heavy_Katana` | 2 | 2 |
| `Heavy_Assassin` | 9 | 9 |
| `Frank_GreatSword_Attack_Ambush` | 1 | 1 |
| `Frank_GreatSword_Attack_Execution1` | 1 | 1 |
| `Frank_GreatSword_Attack_Execution2` | 1 | 1 |
| `Frank_GreatSword_Attack_Execution3` | 3 | 3 |
| `Samurai_Execution01` | 2 | 2 |
| `Samurai_Execution10` | 2 | 2 |
| `combo_01` | 3 | 3 |
| `combo_02` | 7 | 7 |
| `combo_03` | 5 | 5 |

Đã chuyển từ Meridian qua CinderGate, Moonveil và trở lại Tideworks. Ở mỗi sàn, kiểm tra ánh sáng và 15 vị trí trên mặt đấu bằng raycast. Phép thử dùng scene sao riêng với LiveKit tắt. Unity Quick Search phát sinh ngoại lệ khi khởi tạo chỉ mục trình biên tập. Các lượt kiểm tra Play Mode hoàn tất.
