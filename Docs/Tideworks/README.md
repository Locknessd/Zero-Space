# Tideworks – East Basin

Đấu trường trong `Assets/Scenes/BattleScene.unity` là sân bảo trì một trạm bơm thủy triều lúc chạng vạng sau mưa. Hai võ sĩ đứng trên cầu cảng, trước nhịp vòm giữa mở ra bến tàu. Ảnh dưới đây được chụp trong Play Mode bằng camera của scene.

![Mankey bên trái và Pepe bên phải, trên cầu cảng trước nhà bơm](01-Gameplay.jpg)

[So sánh trước và sau ở cùng hai góc máy](Before-After.jpg) · [Góc chính diện](02-Front.jpg) · [Góc bên](03-Side.jpg) · [Toàn cảnh](04-Wide.jpg) · [Ánh sáng và vật liệu](05-Atmosphere.jpg) · [Khung tiếp xúc của đòn Katana](06-Cinematic.jpg)

## 1. Tài nguyên dùng lại

Scene tiếp tục dùng Mankey, Pepe, controller định vị giao đấu, camera `FrankCinematicCamera`, đèn nhân vật và hệ thống cinematic ultimate của dự án. Hai nhà kho, hai thùng gỗ và một thùng phuy dùng model và texture của gói OSARION đã có trong repo. Các instance dùng vật liệu URP của sân. Hai miệng xả hơi dùng sprite khói `CFXM2_T_SingleSmoke` thuộc bộ Cartoon FX của Jean Moreno.

## 2. Tài nguyên nhập thêm

| Nguồn Poly Haven | Dữ liệu sử dụng | Vị trí trong sân |
| --- | --- | --- |
| [Concrete Floor Worn 001](https://polyhaven.com/a/concrete_floor_worn_001) | Albedo, normal, AO và roughness 2K | Sàn bê tông, gờ bến và đá xây |
| [Factory Brick](https://polyhaven.com/a/factory_brick) | Albedo, normal, AO và roughness 1K | Tường gạch, trụ và nhà máy phía xa |
| [Rusty Metal 02](https://polyhaven.com/a/rusty_metal_02) | Albedo, normal, AO và roughness 1K | Các chi tiết sắt gỉ, đường ống và cần cẩu |
| [Belfast Sunset](https://polyhaven.com/a/belfast_sunset) | Panorama HDR 4K, cubemap 1024 px/mặt | Mây thấp, đường chân trời có địa hình và phản chiếu trên nước |
| [Green Metal Rust](https://polyhaven.com/a/green_metal_rust) | Albedo, normal và mask 1K | Lớp sơn xanh sứt trên vỏ máy và cánh bơm |

Ở các vật liệu PBR, roughness được đảo thành smoothness. Một mask dùng chung chứa metallic ở kênh R, AO ở G và smoothness ở A. Các bộ hình học nhà bơm, cánh quạt, cần cẩu, bờ kè, biển men và vệt mòn được tạo riêng cho sân. Mesh, vật liệu và prefab đã được lưu thành asset để Unity tải trực tiếp.

## 3. Nguồn và giấy phép

Năm tài nguyên Poly Haven trong sân được phát hành theo CC0. [Giấy phép Poly Haven](https://polyhaven.com/license)

Các tài nguyên OSARION và Cartoon FX đã có trong dự án. Điều khoản Asset Store áp dụng cho việc dùng chúng trong sản phẩm. Lịch sử mua và quyền theo từng tài khoản thuộc hồ sơ của chủ dự án. [Beat ’Em Up – Game Template 3D](https://assetstore.unity.com/packages/templates/systems/beat-em-up-game-template-3d-98013) · [Jean Moreno trên Unity Asset Store](https://assetstore.unity.com/publishers/1669) · [Unity Asset Store EULA](https://unity.com/legal/as-terms)

## 4. Thiết kế môi trường

Những đường đồng khảm, rãnh thoát nước, vết nứt và dấu sơn nằm sát mặt sàn. Mép cầu cảng có cọc neo và thùng hàng. Ở trung cảnh, bốn bơm dùng chung prefab `Axial pump` nhưng khác kích thước. Cánh bơm quay riêng bên trong thân cố định. Đường ống ngang chạy phía trên nhịp vòm. Nhà chuyển tải được dịch về bên để lộ mây thấp sau khoảng trống giữa hai võ sĩ. Mảng cửa sổ sáng xen lẫn ô tối cho thấy ca đêm đã bắt đầu.

Trên sàn, một mask phủ toàn bộ cầu cảng điều khiển độ sẫm, độ nhẵn và độ gồ của bê tông theo lượng nước đọng. Ngoài bến, mặt kênh chuyển từ phản chiếu cục bộ gần bờ sang phản chiếu trời ở xa.

Sau dãy vòm là kênh nước, nhà chuyển tải, bồn chứa, cần cẩu giàn và đường chân trời. Khi xem góc bên và góc rộng, phần móng kè, các cửa sổ và hai cánh nhà nối dãy vòm với bến. Prefab `East Basin` nhóm riêng sàn, dãy vòm, máy bơm, thiết bị bến, cảnh xa, đèn/probe, hơi nước và móng công trình. [Prefab đấu trường](../../Assets/Rendering/Tideworks/East%20Basin.prefab)

## 5. Ánh sáng và không khí

Đèn chính chiếu xiên 14° từ phía hoàng hôn, Y 34°, cường độ 0,88. Mixed / Baked Indirect giữ bóng chân và vũ khí theo chuyển động. Đèn bù trung tính và đèn viền xanh đi theo tâm giao đấu ở cường độ 3,2 và 4,4. Bốn đèn môi trường thời gian thực gồm hai đèn cầu cảng rọi mặt sàn và hai đèn kiểm tra mặt tua-bin. Sáu đèn tường được bake vào kiến trúc.

Skybox xoay 194°, exposure 0,32. Profile màu riêng của sân đặt post-exposure −0,22 EV. Sương exponential-squared mật độ 0,026 làm dịu khối nhà xa. Mặt sàn, tường vòm và nhà máy dùng UV lightmap riêng, với hai atlas chiếu sáng. Light probe ở 45 vị trí phục vụ vật thể động. Cubemap cục bộ 256 px/mặt được chụp sau khi bake. [Cấu hình bake](../../Assets/Rendering/Tideworks/East%20Basin%20lighting.lighting)

## 6. Camera

Camera gameplay có FOV đứng 42° và ở gần `(−0,03; 1,60; 4,04)` trong tư thế chờ. Tâm hai nhân vật nằm ở khoảng 29% và 70% chiều ngang khung hình. Camera theo dõi và đạo diễn đòn đặc biệt hiện có tiếp tục điều khiển góc máy. Ảnh chính dùng đúng transform và FOV đang chạy. Bốn góc khảo sát dùng cùng camera và pipeline, xuất ảnh 1600 × 900. [Ảnh gameplay](01-Gameplay.jpg) · [Góc máy lúc ra đòn](06-Cinematic.jpg)

## 7. Spawn, va chạm và combat

| | Vị trí thế giới (X, Y, Z), mét | Hướng nhìn | Vị trí trên màn hình |
| --- | --- | --- | --- |
| P1 · Mankey | (1, 0, −0,5) | −X | Trái |
| P2 · Pepe | (−1, 0, −0,5) | +X | Phải |

Hai spawn đối xứng quanh X = 0 và cách nhau đúng 2 m. Sân dùng một BoxCollider 36 × 8,79 m trên layer Environment (11), mặt trên Y = 0. Cả 198 tia từ trên xuống đều trúng đúng mặt sàn trên lưới X từ −16 đến 16 và Z từ −2 đến 3. Controller trả về đích định vị cho cả hai võ sĩ. Play Mode ghi nhận bốn lần tiếp xúc trong chuỗi Katana của P1 rồi đòn nhẹ của P2. Sau đó hai controller hết bận và time scale trở về 1.

## 8. Tối ưu và số đo

Phần sân có 27 MeshRenderer hoạt động, 108 submesh và 73.032 tam giác, tính cả các instance lặp. Các chi tiết tĩnh được gộp theo kết cấu và vật liệu. Bốn bơm dùng chung bộ mesh. Mỗi cánh bơm chỉ quay một transform. Hai hệ hạt có giới hạn tổng cộng 32 hạt. Nước dùng một lượt vẽ opaque và lấy mẫu cubemap đã bake. Pipeline dùng SRP Batcher.

Trong Unity Editor Linux, camera render 1280 × 720 trên RTX 4090, OpenGLCore và CPU i9-13900K. Sau 20 khung làm nóng, khoảng thời gian giữa 100 khung gameplay đứng chờ có trung vị **2,62 ms**, P95 **2,88 ms**. Phép đo bao gồm vòng lặp Editor và lệnh render camera, tách khỏi thao tác đọc ảnh. Đây là số đo cục bộ của Editor.

## 9. Phạm vi kiểm chứng

Đã nạp scene và chạy giao đấu bằng Unity 6000.4.0f1, URP 17.5.0. Đã đối chiếu GUID của vật liệu, mesh, shader, texture và prefab do sân tham chiếu với cơ sở asset của dự án. Kiểm tra scene không phát hiện script bị mất, mesh trống hoặc lỗi shader ở vật liệu sân. Dữ liệu lightmap và 45 probe vẫn nạp lại sau khi mở lại scene.

Lần kiểm tra chạy trực tiếp từ BattleScene trong bản sao dự án, với LiveKit tắt để lấy ảnh cục bộ. Scene bàn giao vẫn bật LiveKit. Đường truyền từ LoadingScene qua WebSocket/LiveKit và hiệu năng trên thiết bị đích chưa được đo trong lượt này. Editor Linux ghi thông báo dịch vụ telemetry/licensing khi khởi tạo.
