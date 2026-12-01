# Combat frame pacing — 2026-11-21

Mục tiêu giữ 1920×1080, 60 FPS; không giảm đồ họa, đổi codec/encoder hoặc sửa battle/Socket.IO/audio.
Thay đổi này cần build lại Linux Player. Chưa có phép đo combat trên VPS cho phiên bản này.

## Phát hiện trong source

- `BattleWeaponTrails.Play` trước đây lấy mẫu toàn bộ phần tương lai của một vệt kiếm ngay lúc phát cue:
  tối đa 96 bước + mẫu đầu, mỗi bước gọi `FrankBattlePairPlayback.EvaluateAt` cho cả cặp nhân vật.
  `EvaluateAt` bao gồm retarget, grounding và vị trí vũ khí. Đây là khối lượng CPU dồn vào frame tung chiêu;
  chưa có số đo khẳng định đó là nguyên nhân duy nhất của FPS trên FE.
- `BomSkillEffects.Show` tạo Text/Outline/GameObject theo hit rồi Destroy khi hết 1,6 giây.
- `BomStatusVfx.Sync` hủy và tạo lại cây ParticleSystem khi slot chuyển loại trạng thái.
- Lookup calibration của vũ khí dùng predicate bắt giữ biến tại mỗi lần đọc hình học.

## Thay đổi

- Giữ mật độ quỹ đạo cũ (120/240 mẫu/giây); lấy mẫu tăng dần theo presentation clock.
  Mỗi đợt tối đa 12 mẫu; không bake trước cả vệt. Tổng budget lấy mẫu trong một lần `Advance` là 12.
  Khi frame nhảy xa, bỏ lịch sử vệt chưa nhìn thấy thay vì dồn việc catch-up.
  Các contact cue, damage, event order và thời gian animation vẫn do luồng cũ xử lý.
  Phần đầu vệt vẫn bám vị trí thật của lưỡi kiếm. Luôn khôi phục pose/time sau khi lấy mẫu.
- Tái sử dụng bộ 12 popup sát thương, buffer vertex/index của ribbon và lookup calibration.
- Tạo trước catalog VFX trạng thái/heal khi scene khởi tạo; giữ root không dùng ở trạng thái inactive.
  Vẫn tối đa 3 trạng thái đang hiển thị mỗi nhân vật; heal độc lập, reset không cộng dồn.
  Đánh đổi: thêm thời gian khởi tạo và bộ nhớ cho các hiệu ứng inactive, tránh Instantiate trong hit.
- Marker Unity Profiler `BOM.VFX.TrailSampling` giúp đo riêng phần sample.
- `[StreamingPerf]` thêm `frameP95Ms`, `framesOver20Ms`, `framesOver33Ms`.
  Các counter mới thuộc từng cửa sổ log, không phải số tích lũy cả phiên.
  P95 là cận trên histogram theo ms, bucket cuối `>=100`; `gpuFrameMs=0` vẫn không chứng minh GPU rảnh.

## Kiểm tra local

Chạy `Tools → Streaming → BOM → Validate Combat Performance Pools` trong Edit mode.
Validator mở preview scene riêng, không lưu scene và không kết nối production.

- 600 popup qua 5 vòng: giữ instance ID, cap 12, Clear nhiều lần và cleanup.
- Các trạng thái/heal qua nhiều vòng: không tạo ParticleSystem mới, cap 3, KO và cleanup.
- Validator weapon trails: normal/lethal, hai phía, 60 Hz cho các vũ khí nhanh, frame jump,
  contact count, blade alignment, pose clock, deduplication, cancel và giới hạn sample.
- Báo cáo: `Logs/CombatPerformance-20261121/validation.json`.
  Cleanup trong preview được gọi tường minh vì component chưa chạy Awake của Player.

## Đo trên VPS sau khi cập nhật Player

Giữ nguyên `renderer.env`, native FFI đang dùng, credentials, DISPLAY, audio và identity.
Không thay native plugin đã được xác minh trên host bằng bootstrap plugin từ build mới.
Nếu chuyển plugin sang thư mục Player mới, chạy lại verifier ABI/dependency/session hiện có trước khi chạy.
Giữ toàn bộ thư mục bản cũ để rollback, dừng process/supervisor trước khi thay build.

Thu ít nhất 60–120 giây gồm nghỉ và nhiều chiêu/combo liên tiếp:

```bash
cd /workspace/bom-renderer
grep -E '\[StreamingPerf\]|\[StreamingWebRTC\]|step=Profile|EncoderRequirementFailure' logs/Player.log | tail -n 80
nvidia-smi dmon -s u -d 1
```

Trong terminal khác, nếu đã có `pidstat`:

```bash
renderer_pid="$(pgrep -n -f '[B]omRenderer.x86_64')"
pidstat -t -u -r -p "$renderer_pid" 1
```

Đối chiếu cùng timestamp, không đồng nhất FPS Unity với FPS FE:

| Dấu hiệu | Chỗ cần kiểm tra tiếp |
| --- | --- |
| render/capture/FFI cùng giảm khi đánh; frame p95/max tăng | Main thread, retarget/VFX/UI, GC, GPU frame time |
| Render/FFI vẫn gần 60 nhưng encode FPS giảm | Encoder thực tế, quota CPU, thread, conversion/queue và rate control native |
| Encode/send gần 60 nhưng FE giảm | SFU/subscription, băng thông/loss, giải mã và render của trình duyệt |

60 FPS tương ứng 16,67 ms/frame. P95 dưới 20 ms chưa bảo đảm không có frame chậm;
phải xét cả max, số frame vượt ngưỡng và FPS encoded/decoded/rendered phía FE.
Nếu encoder thực tế vẫn là OpenH264, tải mã hóa có thể tăng khi chuyển động/VFX phức tạp.
Không có log mới để xác nhận NVENC đang active hoặc xác định giới hạn encoder trong phiên hiện tại.
Không đặt lại requirement hay đổi encoder để che lỗi, không nhân đôi frame cũ để báo 60 FPS.

Nghiệm thu bằng combat thực tế trên VM; không suy ra đạt 60 FPS từ compile hoặc test offline.
Nếu có regression, dừng Player mới, trở lại nguyên thư mục/config/plugin cũ rồi dùng launcher cũ.
