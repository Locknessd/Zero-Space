# Giữ pose ngã sau KO — 2026-11-11

## Nguyên nhân

HoldServerDownPose trước đây ResetCombat, lấy hitAnim của Light_JPBOM rồi nhảy tới normalizedTime=.99
trên controller Hit. Đường này bỏ qua source retarget, root/bone offsets và hiệu chỉnh floor của paired player,
nên nhân vật có thể đứng nửa người dưới sàn sau khi animation thực tế đã kết thúc.

## Cách sửa

- Paired player lưu skeleton của receiver tại cuối source motion đã áp grounding, trước khi model/get-up được reset.
- Chỉ một pose nằm/ngả hợp lệ được dùng làm pose KO; không giữ endpoint đứng của một reaction làm tư thế chết.
- Khi HP hiển thị về 0, paired player bỏ riêng get-up của receiver tại cuối source motion và giữ pose ngã.
  Attacker vẫn hoàn tất recovery; cả hai sequence vẫn complete thành công, cho phép gửi animation_ended đúng một lần.
- Giữ ngã ở HP=0 chỉ là trạng thái trình diễn, chưa đặt IsDead hay quyết định KO/thắng thua.
  Nếu BE hồi HP trước khi xác nhận DYING/KO, giải phóng giữ tạm để nhân vật diễn tiếp.
- ACTION_ENDED/reset action giữ pose HP=0 trong khi chờ BE. DYING_STARTED/MATCH_ENDED xác nhận pose đang giữ;
  không đứng dậy/ngã lại, không thay bằng raw hit clip hay cộng một khoảng Y tùy ý.
- Snapshot/PRESENTATION_DELTA về HP=0 sau khi animation đã hoàn tất cũng giữ pose ngã, không chờ lệnh KO mới ngã.
- Cache giữ root và các bone của Humanoid/body skin, không phụ thuộc các prop tạm bị hủy khi kết thúc đòn.
- Animator được tạm dừng trong thời gian giữ; LateUpdate duy trì pose để không bị controller/root write kéo lệch.
- Khi không có cache (vào giữa trận/đã kết thúc, hoặc clip kết thúc đứng), dùng receiver driver của Light_JPBOM
  để lấy pose ngã có retarget và grounding, giữ vị trí X/lane hiện tại. Không chạy lại trận hay phát hit giả.
- DYING → KO lặp lại không đổi pose. Snapshot cùng trận đang DYING/ENDED giữ cache.
- REVIVED và trận mới giải phóng pose, khôi phục Animator và xóa cache. Damage, timing signal và luật BE giữ nguyên.

## Kiểm tra

Menu: `Tools → Streaming → BOM → Validate Grounded KO Poses`.
Kiểm tra trên bản sao hai nhân vật trong preview scene; tách SFX/VFX và positioning khỏi trận đang chạy.
Không tạo trận BE, không gửi animation signal, không sửa/lưu asset scene.

Các case gồm Light_1, combo_02, Heavy_2, Heavy_7, Frank_GreatSword_Attack_Execution3 ở hai chiều,
và snapshot fallback của Pepe/Mankey. So sánh vị trí xương và body skin trước/sau giữ pose,
thử giữ lặp, ghi đè root, hồi sinh và reset trận mới. Xuất PNG kiểm tra hình ảnh.
Case hồi quy HP=0: Heavy_7 và Light_1 trên hai avatar, kiểm tra không vào GetUp, vẫn complete một lần,
ACTION_ENDED → DYING/KO đến trễ giữ nguyên pose, hồi HP/hồi sinh giải phóng đúng cách.
Case còn HP: Heavy_7 vẫn đứng dậy và complete bình thường.

Kết quả/ảnh: `Temp/BomDownPoseValidation/report.json` và các PNG cùng thư mục.
Temp có thể bị Unity xóa sau khi đóng project.

Lần kiểm tra trước bản chặn get-up: PASS 154 mục, 12 case trên Pepe/Mankey.
Các endpoint được giữ có sai lệch vị trí xương
nhỏ hơn 0,000001 đơn vị so với source frame; body-skin floor không bị kéo xuống sau KO.
Đã xem ảnh fallback của cả hai nhân vật và các ảnh source/combo của Pepe, xác nhận tư thế nằm.
C# runtime/Editor đã compile với references Unity thật; 2.095 assertion state/damage có sẵn vẫn pass.
Hash scene nguồn LoadingScene và BattleScene không đổi. Không tạo hoặc điều khiển trận BE trong kiểm tra này.

Bản chặn get-up ở HP=0 đã kiểm tra trong Unity: PASS 236 mục, 18 case trên hai avatar.
Heavy_7/Light_1 ở HP=0 không vào GetUp; hai role complete đúng một lần, ACTION_ENDED giữ pose,
DYING/KO đến trễ không làm ngã lại, hồi HP/hồi sinh giải phóng đúng. Heavy_7 còn HP vẫn phục hồi bình thường.
Đã xem ảnh `ZeroHP-Heavy_7-Pepe.png` và `ZeroHP-Heavy_7-Mankey.png`: cả hai nằm trên sàn.
C# runtime/Editor compile không lỗi; hash hai scene nguồn vẫn giữ nguyên.

Sau khi Unity compile xong, chạy LoadingScene và tạo một trận BE mới để kiểm tra chuyển động liền mạch
trên sân thật. Việc kiểm tra clone không thay thế một trận BE đầy đủ.
