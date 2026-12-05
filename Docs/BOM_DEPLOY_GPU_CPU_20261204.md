# BOM Renderer — handover GPU và CPU ngày 04/12/2026

Hai candidate dùng lại Linux Unity Player đã build ngày 04/12/2026; không build lại Unity trong bước publish.
Gói phát hành được kiểm tra và thay thư viện FFI bootstrap bằng FFI prebuilt đúng policy của từng bản.
**Repo và toàn bộ release assets PRIVATE. Trạng thái: PENDING_VM_VALIDATION.**

| VPS | Release private | Encoder / render | Hướng dẫn và lệnh PuTTY |
|---|---|---|---|
| Có GPU NVIDIA | [v2026.12.04.1](https://github.com/s0nkate/bom-renderer-deploy/releases/tag/v2026.12.04.1) | NVENC_REQUIRED / NVIDIA OpenGL | [DEPLOY-GPU.md](../Deployment/DEPLOY-GPU.md) |
| Không GPU | [v2026.12.04.2](https://github.com/s0nkate/bom-renderer-deploy/releases/tag/v2026.12.04.2) | OpenH264 SOFTWARE / Mesa llvmpipe + Xvfb | [DEPLOY-CPU.md](../Deployment/DEPLOY-CPU.md) |

Hướng dẫn trên GitHub private:
[GPU](https://github.com/s0nkate/bom-renderer-deploy/blob/main/DEPLOY-GPU.md),
[CPU](https://github.com/s0nkate/bom-renderer-deploy/blob/main/DEPLOY-CPU.md).
Mỗi guide có một lệnh complete pin bootstrap commit/SHA256 và archive SHA256.
VPS không cần gh, WinSCP, Unity Editor hoặc clone source; nhập fine-grained PAT ở prompt ẩn.
PAT chỉ được truy cập repo `bom-renderer-deploy`, Contents Read-only và Metadata Read-only.
Renderer token Backend là credential riêng; nhập tại prompt ẩn khi cài mới.

## Checksums

| Thành phần | SHA256 |
|---|---|
| ZIP GPU, 345289562 bytes | `18b3c01a78a8af551992580031b43ab3b1a3f4e25d4fdb3a1b50e322385f9b4c` |
| ZIP CPU, 345200976 bytes | `75bacd8d15577add16f38db96ab5f772e4009296ee1300983f2180ef78a2ea6e` |
| FFI GPU, tái sử dụng CI trước | `0791abb048dc9b56d9b6e02fc8a875452a1cf9e772140dc52b5d950e6bcfd9db` |
| FFI CPU, private CI 47320147981 | `18197438c49b1851a07deee95b1ce64004c1784763e90f68b98b9274f0fd62cb` |

Mỗi release gồm `BomRenderer-Linux-x86_64.zip`, `SHA256SUMS`, `build-manifest.json`, `release-notes.md`.
ZIP curated cho private token deployment khác ZIP full-tools local ban đầu;
không lẫn checksum giữa các gói. Runtime private chứa compiled Unity/assets và các tool cần chạy,
không chứa native source/build bundle, Unity source, credentials hoặc lịch sử Git.

## Profile chung

- H.264, simulcast ABI2 với ba layer 1920×1080 / 1280×720 / 854×480.
- Target 60 FPS, target bitrate lần lượt 6500 / 2500 / 1000 kbps, chịu congestion control.
- Room `bom-arena-live`, video `battle-camera`, audio `battle-audio`.
- ID ổn định `gpu1/gpu2` hoặc `cpu1/cpu2`; identity `unity-bom-arena-live-{rendererId}`.
- Gameplay/RAGE, Socket.IO, audio, dynamic YOU/OTHER và heartbeat vẫn dùng compiled game đã build.
- Bản GPU không fallback âm thầm. Bản CPU chủ động dùng software; CPU 60 FPS chưa được bảo đảm.

## Cài đặt và vận hành

Đăng nhập PuTTY, copy lệnh từ đúng guide và nhập token tại prompt ẩn. Installer kiểm tra hash,
dependency/ABI, cấu hình display/audio, giữ ID/token khi redeploy và bật supervision.
Đóng PuTTY không dừng renderer. Không thêm `-nographics` hoặc dùng Dedicated Server.
Setup chờ APT lock an toàn, không kill unattended-upgrades và không thay NVIDIA driver.

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
sudo tail -F /workspace/bom-renderer/logs/Player.log
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py --renderer-dir /workspace/bom-renderer --seconds 60 --out /tmp/bom-60s
```

Giữ viewer FE subscribed khi thu log. Chứng minh ba layer bằng RID khác nhau, encoded dimensions và
encoded/sent counters tăng trong cùng stats batch. GPU phải có NVIDIA H264 và hardwareEncoding=true;
CPU phải có OpenH264, EncoderBackendSoftware và hardwareEncoding=false.
Đối chiếu render/capture/FFI/encoder/outbound FPS với browser decoded/rendered FPS trong combat.

Release cũ giữ trong `.releases`, state/log/credential trong `.shared`.
Activation thất bại được transaction rollback. Nếu hiệu năng kém sau khi chạy, redeploy bằng lệnh pinned
của release trước cùng variant và cùng renderer ID; không chép plugin lẻ hoặc sửa symlink đang chạy.
Xem `/workspace/bom-renderer.shared/release.json` để biết current/previous.

## Phạm vi xác minh

Local: 36 deployment/security tests, 8 CPU variant tests và 5 native install transaction tests đã pass.
Đã kiểm tra manifest/hash, ZIP CRC, secret scan, shell syntax và private artifact allowlist.
FFI CPU build/load trên Ubuntu 22.04 glibc 2.35 đã pass trong private GitHub Actions;
policy ABI1, simulcast ABI2, exact 480p contract1, software capability1.
FFI GPU tái sử dụng artifact đã có ABI/compiled-NVENC attestation.

Chưa chạy VPS trong lần này. Hardware NVENC sessions, three-RID media thực,
audio, hot standby/failover và FPS combat/FE của hai candidate đều **PENDING_VM_VALIDATION**.
Không thay Unity executable/plugin/service trên VPS production trong bước publish này.

Native và deployment tools được checkpoint vào repo private `s0nkate/bom-renderer-source`.
Không push thêm Unity source/assets hoặc lịch sử project; `origin` của project hiện PUBLIC.
