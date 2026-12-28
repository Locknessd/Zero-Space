# BOM renderer — slot BE, pool vũ khí và animation

Cập nhật 2026-12-06 theo hợp đồng xả bình trong issue #1, giữ tương thích Ultimate tùy chọn.

## Luật production RAGE

`snapshot.rules = "RAGE"` chọn luật mới. `ACTION_STARTED kind=ATTACK, slot:null` chọn riêng
`SlapFace_Sequence1/2` hoặc `KickGroin_Sequence1/2`, mỗi action có một contact. Bốn FBX KickGroin
là hai cặp đánh/nhận; cả hai avatar dùng được mỗi cặp. Ba `Vol10_CmnAtemi/2/3` đã được bỏ khỏi
registry và pool của BattleScene; không xóa asset nguồn.

Khi Ultimate tắt, `ACTION_STARTED kind=ATTACK, slot:0..9` là **xả bình**, chọn pool vũ khí
theo bảng §3.3 bên dưới. Unity chọn biến thể có số contact bằng `hitTimeline.length` và còn đủ deadline.
VFX vũ khí bật ở cả bắt đầu và contact; chỉ đòn thường RAGE `slot:null` bỏ lớp VFX skill bổ sung.
Nếu không có biến thể khớp, log ghi `requiredContacts/availableContacts` để BE đối chiếu số hit;
không dựng thêm hit giả hoặc đổi nhầm sang đòn thường.

`SKILL_CHARGES {side,pending,damage,released}` chỉ cập nhật metadata. Snapshot khôi phục
`sides.X.ultimate.charges/chargeDamage`; animation luôn đợi `ACTION_STARTED`. Damage dùng Int64 centi
và tổng HP/Block từ `hitTimeline`; không suy ra sát thương từ số bình hay ép về Int32.

`SKILL_USED kind=ATTACK` chỉ cập nhật `energy/threshold`, không diễn animation. Snapshot cung cấp
nộ và ngưỡng ban đầu. Khi BE bật Ultimate, `ULTIMATE_READY` bật aura; `ACTION_STARTED kind=ULTIMATE` đưa nộ về 0,
tắt aura và dùng `Rage_Ultimate` với ba contact. `finalOfTurn:false` giữ pose cuối, gửi
`animation_ended` rồi chờ đòn tiếp theo; không gửi `near_turn_end` cho action này.

HP tối đa đọc từ `maxHp` hoặc `MATCH_CREATED.hp`, hiển thị centi / 100. Không suy ra HP tối đa
từ HP hiện tại và không dùng ví dụ HP cũ làm mặc định. Ngưỡng nộ cũng không hardcode 10.
Block luôn 0 và được ẩn trong HUD RAGE. Không hiện status/skill VFX từ `effect`, bỏ qua
`BLOCK_ADDED`, `EFFECT_APPLIED`, `EFFECT_TICK`, `ENERGY_DRAINED`, `AUTO_HIT_ADDED`, `SLOT_LOCKED`.
Giữ VFX hồi máu, aura Ultimate sẵn sàng và presentation va chạm của animation.

Bảng slot/vũ khí phía dưới dùng chung cho **SLOTS** và **RAGE xả bình**. Đòn thường RAGE `slot:null`
vẫn dùng pool tay không riêng. Tín hiệu `hit_frame`, `near_turn_end`, `animation_ended` giữ giao thức hiện có;
đòn `finalOfTurn:true` gửi `near_turn_end` trước completion nếu cửa sổ một giây bị vượt qua.

Pool đòn thường gồm `Light_1`, `Light_3`, `Light_JPBOM`, `Light_SIHO`, hai SlapFace và hai KickGroin.
Mỗi đòn giữ một contact đã có trong timeline và recovery gốc; lựa chọn vẫn xét deadline và tránh lặp ngay.
UI READY → FIGHT chỉ xuất hiện đầu một match mới, không trì hoãn animation/tín hiệu BE và không phát lại
khi vào giữa trận, reconnect hoặc đổi vai primary/standby.

## Slot BE trong SLOTS (legacy)

Payload trong tài liệu BE dùng `slot`, không dùng cùng thứ tự với pool ID ở bảng tiếp theo.
Khi có slot và `bomAllowLegacySlotFallback=true` (mặc định), Unity ưu tiên slot kể cả payload có weaponId khác.

| slot | Skill web trong doc | Biểu diễn Unity | Pool ID |
| --- | --- | --- | --- |
| 0 | Twin Blades | Dual Swords | 3 |
| 1 | Battle Axe | Heavy Axe | 1 |
| 2 | Spear | Spear | 6 |
| 3 | Crossfire | Gun Sword combo | 8 |
| 4 | Katana | Katana | 5 |
| 5 | Dagger | Assassin Sword | 2 |
| 6 | Power Punch | Tay không | 0 |
| 7 | Grapple | Đại kiếm từ GreatSword_Animset theo chỉnh sửa người dùng | 9 |
| 8 | Great Sword | Đại kiếm Heavy_6 từ pack Frank | 4 |
| 9 | Sword & Shield | Kiếm và khiên | 7 |

Chỉnh sửa người dùng ngày 2026-11-11 ưu tiên hơn tên Grapple của slot 7 trong doc.
ENERGY_DRAIN của slot 7 vẫn theo payload BE và hiển thị text dưới HP, không đổi luật theo vũ khí.
Các move `Frank_GreatSword_Attack_*` mang prefix của hệ retarget; asset vũ khí nguồn thực tế là
`Assets/GreatSword_Animset/Model/Weapon/GreatSword_01.FBX`, khác pack Frank dùng cho Heavy_6.
Menu Validate Slot Mapping and Authored HUD kiểm tra source asset, cả hai phe và thanh HP cũ.

## Bảng wire ID

| weaponId | Loại | Animation đăng ký hiện có | VFX khi chạm |
| --- | --- | --- | --- |
| 0 | None / tay không | Light_1, Light_3, 3 throw, 2 SlapFace, 2 KickGroin | Hai vòng xung lực trắng/vàng, bụi |
| 1 | Heavy Axe | Heavy_2 | Cung rìu cam dày, tia va đập, mảnh vỡ |
| 2 | Assassin Sword | Heavy_Assassin | Vệt đâm đỏ, tia mảnh |
| 3 | Dual Swords | Heavy_8 | Hai đường chém chữ X xanh ngọc |
| 4 | Frank Greatsword | Heavy_6 | Cung chém xanh lam rộng, lõi trắng |
| 5 | Katana | Heavy_Katana, Samurai_Execution01, Samurai_Execution10 | Chém hồng mảnh, đường lóe trắng |
| 6 | Spear | Heavy_7 | Đường đâm cyan và mũi xuyên |
| 7 | Sword + Shield | Heavy_5 | Hai vòng lục giác xanh/vàng, tia chắn |
| 8 | Combo Gun Sword | combo_01, combo_02, combo_03 | Chớp súng/tracer và cung kiếm |
| 9 | Execution Greatsword | Frank_GreatSword_Attack_Ambush, Execution1, Execution2, Execution3 | Ấn tím, sét góc cạnh |

Tên đầy đủ của nhóm 9: `Frank_GreatSword_Attack_Execution1/2/3` và `Frank_GreatSword_Attack_Ambush`.
Samurai Execution dùng Katana nên thuộc ID 5; không trộn với Execution Greatsword ID 9.
None có các move: Light_1, Light_3, Light_JPBOM, Light_SIHO, Light_GSWING,
SlapFace_Sequence1/2, KickGroin_Sequence1/2. Ultimate `Rage_Ultimate` giữ riêng,
không rơi vào random Attack. Clip `Heavy_Eragon_Standing` gốc vẫn giữ cho các công cụ xem animation.

Các nhóm có một animation hợp lệ dùng animation đó. Không tạo clip giả hoặc dùng clip sai loại vũ khí
để làm pool có vẻ đa dạng. Thêm animation đã author đầy đủ vào fighter pool rồi bổ sung tên trong
`GameManager → BOM weapon IDs 0-9` để mở rộng sau này.

## Dữ liệu BE

BE có thể giữ nguyên `ACTION_STARTED.slot` 0–9 theo doc; không bắt buộc bổ sung weaponId.
`weaponId` integer 0–9 là lựa chọn tương thích khi action không có slot, hoặc tắt ánh xạ slot trong Inspector.
Không diễn giải `slot` thành weaponId theo cùng số vì thứ tự hai bảng khác nhau.

Ví dụ hình dạng payload (damage/HP dưới đây chỉ minh họa schema, BE phải tính thật):

```json
{
  "actionId": "<CURRENT_ACTION_ID>",
  "kind": "ATTACK",
  "actor": "A",
  "target": "B",
  "weaponId": 8,
  "slot": 3,
  "finalOfTurn": true,
  "hitTimeline": [
    { "hitIndex": 1, "damage": 100, "hpLoss": 100, "blockLoss": 0 }
  ],
  "deadline": 0,
  "effect": null,
  "modifiers": { "crit": false }
}
```

Thay actionId/deadline bằng dữ liệu hiện tại thật; `deadline=0` không dùng để chạy.
`weapon_id` được chấp nhận làm alias; khuyên thống nhất `weaponId`.
`animationId` tùy chọn là tên đầy đủ của một variant trong pool nếu BE muốn chỉ định variant cụ thể.
ID sai/animation sai nhóm bị từ chối, không tự rơi vào None hoặc random vũ khí khác.

## Random animation và chia đều tổng HP/Block

Theo yêu cầu mới ngày 2026-11-11, số hit BE gửi không giới hạn việc chọn animation.
Unity cộng tổng hpLoss và blockLoss trong hitTimeline, bỏ phần của entry miss=true,
rồi chia đều hai tổng độc lập cho số contact thực tế của clip được chọn. Không tính lại damage theo luật game.
Đơn vị vẫn là centi: phần dư nguyên được rải mỗi contact thêm 1 centi, không mất hoặc thêm tổng damage.
Ví dụ BE gửi một hit trừ 90.000 centi, clip có 9 contact: mỗi contact trừ 10.000 centi.

Unity random trong các variant thỏa:

1. Đúng nhóm weaponId, đúng loại prop, có registered attack/reaction hợp lệ cho phe đánh.
2. Có ít nhất một contact được author trong SFX/presentation timeline; không cần bằng hitTimeline.length.
3. Thời lượng motion/recovery ước lượng + khoảng dự phòng nằm trong deadline còn lại.
4. Nếu có animationId thì khớp tên đó. Khi có nhiều ứng viên, tránh lặp variant ngay trước trong cùng phe/nhóm.

Không có ứng viên → log lỗi rõ nhóm/animationId/deadline và chờ deadline/resync của server.
Không phát animation_ended giả để biến một animation lỗi thành thành công.

BE có thể gửi một hit tổng cho mọi vũ khí. Gun Sword có thể random cả combo_01/02/03 với cùng một tổng,
miễn deadline đủ cho clip. animationId vẫn là tùy chọn để BE chỉ định variant.
Nếu tất cả entry đều miss, mọi contact diễn MISS và không trừ HP/Block. Khi chỉ một phần entry miss,
Unity rải tổng loss còn lại trên toàn bộ contact, không giữ vị trí MISS của timeline gốc.

### Tín hiệu BE và đối chiếu HP

hit_frame và finalHitIndex vẫn dùng phạm vi hit của BE, không gửi contact index Unity vượt số hit server.
Sau contact thứ i trong M contact, watermark BE là floor(i * N / M), với N = hitTimeline.length.
Chỉ gửi khi watermark tăng; BE hỗ trợ công bố các hit bị bỏ qua tới watermark đó (§4.2 tài liệu nền).
Với N=1, M=9: Unity trừ local từng contact, gửi hit_frame=1 tại contact cuối và animation_ended=1
sau khi cả hai nhân vật hồi tư thế xong. FE dùng số hit BE có thể chỉ đổi HP ở contact cuối.

PRESENTATION_DELTA cập nhật giá trị chuẩn. HUD bù phần damage BE đã công bố nhưng animation chưa diễn,
và phần đã diễn nhưng chưa được xác nhận; không trừ hai lần hoặc nhảy hết máu ở ACK đầu.
Heal, Block, DOT tiếp tục cập nhật ngay. Timeout/ngắt action bỏ phần bù chưa diễn để theo state server.
Snapshot/reconnect/đổi trận xóa kế hoạch cũ, không replay. Kết quả/ngã vẫn do BE quyết định.

Menu **Tools → Streaming → BOM → Validate 10 Weapons and Export BE Manifest** xuất asset thật tại:

- `Docs/BomWeapons/manifest-A.json`
- `Docs/BomWeapons/manifest-B.json`

Mỗi dòng có weaponId, animationId, hitCount, contactSeconds, estimatedTotalMs (motion + recovery).
Timeout còn cần approach, impact hold/slow motion, frame rate và network jitter; không coi ước lượng là cam kết thời gian.
hitCount trong manifest là số contact của clip để kiểm tra phần hình ảnh, không phải yêu cầu BE gửi cùng số hit.

## Thứ tự slot và pool

Khi có slot và `bomAllowLegacySlotFallback=true`:

| slot cũ | 0 | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| pool ID | 3 | 1 | 6 | 8 | 5 | 2 | 0 | 9 | 4 | 7 |

Slot 7 chọn được pack đại kiếm riêng mà không cần BE gửi weaponId.
Slot sai bị báo lỗi, không tự rơi sang tay không hoặc chọn theo field khác.

## HUD dùng thanh máu có sẵn

BomArenaHud giữ thanh HP, sprite, màu, hướng và layout của MemeBattleUI đã gắn trong BattleScene.
Theo spreadsheet cập nhật 2026-11-17, thêm hai thanh Shield/Ultimate dưới HP, glow tại đầu thanh Ultimate,
icon + nhãn tiếng Anh đỏ/xanh dưới hai thanh. Giữ thông tin level, rescues, turn và điều kiện hấp hối/KO.
Thanh rage cũ được ẩn khi HUD mới hoạt động để tránh hiển thị Ultimate hai lần.
Chi tiết và cách kiểm tra: [BOM_HUD_VFX_UPDATE.md](BOM_HUD_VFX_UPDATE.md).
UpdateServerHealth dùng centi cho tỷ lệ thanh, chia 100 để định dạng text, không gọi observer KO theo HP=0.
HP chạm 0 vẫn diễn tiếp; chỉ DYING_STARTED/MATCH_ENDED ra lệnh ngã/KO theo BE.

## Gắn vũ khí và cleanup

Chọn move trước rồi gọi `CharacterCombat.ExecuteAttack`. Hệ thống source rig sẵn có gắn đúng prop/source driver
của move, bao gồm prefab kiếm Execution và socket đã author; không bật đồng thời vũ khí base trên nhân vật.
Sau action/reset/disable, source playback và equipment ownership hiện có trả nhân vật về trạng thái phù hợp.
Không đổi số enum TrumpWeaponManager hoặc sửa prefab/animation/scene đã author để ánh xạ wire IDs.

VFX mới không có collider/damage script. Tối đa 72 stroke và 12 particle system tái sử dụng;
shader nằm trong Resources/Bom để có trong build, không phụ thuộc Shader.Find bị strip.
MISS không phát impact/damage VFX nhưng vẫn gửi hit_frame đúng contact clock.

## Hiệu ứng stack theo tài liệu mới

Weapon VFX là hình thức đòn đánh. Skill effect là dữ liệu BE, không tự buộc theo ID vũ khí.
Hỗ trợ 10 trạng thái/hiệu ứng: WEAKEN, VULNERABILITY, ANTI_HEAL, BURN, POISON, BLEED,
ARMOR_BREAK, ENERGY_DRAIN, CRIT, BLIND. Theo spreadsheet và xác nhận 2026-11-17, dùng Cartoon FX Remaster,
tối đa ba VFX trạng thái đồng thời mỗi nhân vật; VFX hồi máu riêng và chỉ reset khi hồi máu tiếp.
Nhãn có icon, nền và chữ đỏ cho debuff; xanh lá cho buff/hồi máu/hồi sinh.
Tên hiệu ứng hiển thị tiếng Anh kèm số lượt còn lại và tự xuống dòng dưới thanh Shield/Ultimate.
Status đang hiệu lực giữ theo turnNo; thông báo ngắn như heal, drain, revive, MISS/CRIT hiện 2 giây tại cùng vùng nhãn.
CRIT trên phe đánh là buff xanh; thông báo trúng chí mạng trên phe nhận là nhãn đỏ riêng.
Energy Drain hiện nhãn đỏ ở phe mất năng lượng và xanh ở phe nhận; MISS là nhãn trung tính.

- `status.effects[]` và turnNo dùng để hiển thị lớp còn hiệu lực, thay toàn bộ trạng thái cũ khi nhận state mới.
- `ENERGY_DRAINED.energy.A/B` đặt lại năng lượng, cập nhật thanh Ultimate và thông báo dưới HP.
- `modifiers.crit`, weakenPpm, vulnerabilityPpm, armorBreakPpm chỉ chọn biểu diễn; không tính lại damage.
- HP vẫn theo predicted contact + PRESENTATION_DELTA.shownHp; state định kỳ không làm HP nhảy trước video.
- Shader/VFX cần kiểm tra GPU bằng menu **Render 10 Weapon VFX Previews**; ảnh nằm trong Temp/BomWeaponVfx.

## Kiểm thử bàn giao

1. Export manifest cho cả A/B, kiểm tra shader không lỗi và 10 pool đều có animation hợp lệ.
2. Cho BE gửi mỗi weaponId ở cả hai phe; nhìn đúng prop và đúng pool.
3. Gửi một hit tổng, thử nhiều lần: cả combo 3/5/7 contact chạy được và tổng HP/Block không đổi.
4. Thử hai Greatsword: ID 4 không dùng prefab/animation Execution, ID 9 không rơi vào Heavy_6.
5. Thử ID/pinned animation sai hoặc không có tổng: báo lỗi; số hit khác clip không còn là lỗi.
6. Thử MISS, CRIT, Energy Drain, tick DOT, expiry turn và revive; HP/energy/status khớp BE.
7. Mất socket/reconnect/đổi trận và tắt scene: action cũ không gửi nhịp vào trận mới, pool VFX được cleanup.
8. Xem video qua LiveKit, camera/HUD đúng chiều. Room giữ nguyên qua nhiều trận.

Deploy: [BOM_RENDERER_DEPLOY.md](BOM_RENDERER_DEPLOY.md).
