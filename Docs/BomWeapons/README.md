# Manifest animation thực tế cho BE

Đã export từ BattleScene trong Unity ngày 2026-11-10, cho cả Fighter A và Fighter B.
Từ 2026-11-11, Unity chia tổng HP/Block BE gửi cho contact của clip. BE không cần khớp hit count bên dưới.
`slot` của BE khác pool ID bên dưới: slot 6 → None; slot 7 → ExecutionGreatsword (GreatSword_Animset);
slot 8 → FrankGreatsword. Bảng đầy đủ nằm trong BOM_WEAPON_PROTOCOL.md.
`slots.json` đã export từ preview BattleScene: mỗi slot có pool và danh sách variant A/B thực tế.
Kiểm tra hiện tại: hai phe có cùng tên variant và số hit. Mỗi phe có 26 variant, 10 weaponId.

| weaponId | Nhóm | Số variant | Số contact của animation |
| --- | --- | --- | --- |
| 0 | None | 10 | 1, 2 |
| 1 | Heavy Axe | 1 | 4 |
| 2 | Assassin Sword | 1 | 9 |
| 3 | Dual Swords | 1 | 9 |
| 4 | Frank Greatsword | 1 | 4 |
| 5 | Katana | 3 | 2 |
| 6 | Spear | 1 | 8 |
| 7 | Sword + Shield | 1 | 7 |
| 8 | Gun Sword Combo | 3 | 3, 5, 7 |
| 9 | Execution Greatsword | 4 | 1, 3 |

- [manifest-A.json](manifest-A.json): contact times và thời lượng ước lượng từng variant phe A.
- [manifest-B.json](manifest-B.json): tương ứng phe B.

BE có thể gửi một hit tổng cho combo súng kiếm; Unity random combo_01/02/03 và chia đều tổng cho 3/7/5 contact.
Các payload gửi ngược vẫn dùng hit index gốc của BE. Xem BOM_WEAPON_PROTOCOL.md để biết cách ánh xạ và đối chiếu HP.

estimatedTotalMs gồm motion/recovery, chưa bao gồm đầy đủ approach, hit hold/slow motion và network jitter.
Export lại sau khi thay animation/profile. Manifest là nguồn đối chiếu; bảng tóm tắt này cần cập nhật theo export mới.

Hợp đồng field và chiến lược random: [BOM_WEAPON_PROTOCOL.md](../BOM_WEAPON_PROTOCOL.md).
