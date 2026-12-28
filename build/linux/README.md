# BOM Renderer Linux x86_64

Gói Linux trong `build/linux` của repo `Locknessd/Zero-Space`, nhánh `dev`.
ZIP được lưu bằng Git LFS: dùng Download raw trên GitHub hoặc URL `media.githubusercontent.com`,
không dùng file pointer có vài dòng `version https://git-lfs.github.com/spec/v1` làm ZIP.
Đối chiếu SHA256 với `build/linux/SHA256SUMS` trước khi giải nén.

## Yêu cầu

Ubuntu 22.04/24.04 x86_64, Python >= 3.10, glibc >= 2.35. Với NVIDIA, provider phải cài và expose driver,
graphics/display và NVENC tương thích. Setup không cài hoặc thay NVIDIA driver.
AUTO chọn GPU rendering + H264 NVENC_REQUIRED khi có NVIDIA, hoặc Mesa/Xvfb + OpenH264 khi không có NVIDIA.
NVIDIA có mặt nhưng lỗi driver/encode sẽ báo lỗi, không tự chuyển sang software để che lỗi.
CPU-only không được bảo đảm đạt 1080p60 với đồ họa cao.

Mục tiêu ba lớp: 1920x1080/60/6500 kbps, 1280x720/60/2500 kbps, 854x480/60/1000 kbps.
Bitrate/FPS còn phụ thuộc congestion control và năng lực thực tế. Giữ room `bom-arena-live`, video
`battle-camera`, audio `battle-audio` và renderer ID ổn định, riêng biệt trên từng máy.

## Cài mới

Tải ZIP và SHA256SUMS từ thư mục build/linux. Ví dụ dưới đây cài vào folder riêng;
không giải nén đè lên renderer đang chạy. Lưu folder cũ để rollback.

```bash
mkdir -p /workspace/bom-download
cd /workspace/bom-download
curl -fL --proto '=https' -o BomRenderer-Linux-x86_64.zip https://media.githubusercontent.com/media/Locknessd/Zero-Space/dev/build/linux/BomRenderer-Linux-x86_64.zip
curl -fL --proto '=https' -o SHA256SUMS https://raw.githubusercontent.com/Locknessd/Zero-Space/dev/build/linux/SHA256SUMS
sha256sum -c SHA256SUMS
mkdir -p /workspace/bom-renderer-20261228
python3 -m zipfile -e BomRenderer-Linux-x86_64.zip /workspace/bom-renderer-20261228
cd /workspace/bom-renderer-20261228
cp renderer.env.example renderer.env
chmod 600 renderer.env
```

Thiết lập ID và nhập token BE tại prompt ẩn, không đặt token vào command line/history:

```bash
python3 - <<'PY'
import getpass
from pathlib import Path
import sys
sys.path.insert(0, 'Tools/BomRenderer/Deployment')
from deploy_common import patch_env
renderer_id = input('Stable renderer ID, e.g. gpu1: ').strip()
import re
if not re.fullmatch(r'[A-Za-z0-9_-]{1,32}', renderer_id):
    raise SystemExit('Invalid renderer ID')
token = getpass.getpass('Backend renderer token (hidden): ')
if not token or any(c in token for c in '\r\n'):
    raise SystemExit('Invalid token')
patch_env(Path('renderer.env'), {'BOM_RENDERER_ID': renderer_id, 'BOM_RENDERER_TOKEN': token}, replace=True)
del token
PY
sudo bash ./setup-vps.sh
sudo bash ./start.sh --boot
sudo bash ./check-status.sh --wait 120
```

Setup chờ APT lock an toàn, chuẩn bị userspace dependencies, X11/XAUTHORITY/audio và kiểm tra native ABI2.
Không kill unattended-upgrades/dpkg hoặc xóa lock. Giữ `SDL_IM_MODULE=none XMODIFIERS=@im=none`.
Không dùng Dedicated Server, `-nographics`, `-nosound` hoặc `-quit` khi chạy renderer.
Systemd duy trì process sau khi đóng PuTTY và reboot trên host phù hợp; container cần startup hook của provider.

## Cập nhật / vận hành / rollback

Nếu cập nhật, dừng bản cũ bằng `stop-game.sh`, giải nén vào folder mới rồi copy riêng `renderer.env` và
`BomRenderer.local.json` nếu đang dùng từ folder cũ. Không copy các file private vào repo hoặc ZIP chia sẻ.
Giữ nguyên ID cũ; hai renderer đang chạy cùng lúc phải dùng hai ID khác nhau.

```bash
sudo bash ./check-status.sh --wait 120
sudo bash ./restart-game.sh
tail -F ./logs/Player.log
python3 ./Tools/BomRenderer/collect-vfx-performance.py --renderer-dir "$PWD" --seconds 60 --out /tmp/bom-60s
sudo bash ./stop-game.sh
```

Rollback: stop bản mới, về folder cũ với cùng config/ID, chạy start.sh. Không trộn native FFI hoặc thay file khi
process đang chạy. Chỉ một process cho mỗi ID. Không cần Unity Editor, clone source hoặc build native trên VPS.

## Nghiệm thu

Bản này có HP nhiều lớp, damage từ pool và cú kết liễu giữ pose 0.16s → tốc độ 22%/1.15s → hồi tốc 0.25s,
được giới hạn bởi deadline BE. K.O. và winner vẫn do BE xác nhận. Thử cả hai phe, multi-hit, hồi máu,
snapshot/reconnect, trận kế tiếp và audio. Kiểm tra actual encoder/backend, ba RID/counters và FE decoded FPS;
không suy ra 60 FPS từ cấu hình hoặc GPU utilization. Windows dùng package riêng trong build/win.

Local compile, kiểm tra timing và pair animation không thay cho nghiệm thu NVIDIA/Linux/LiveKit/FE.
Trạng thái runtime: **PENDING_VM_VALIDATION**. Không có production VPS nào được thay đổi trong quá trình build.

Archive SHA256: `b34e67147f675b0c9ad09e85679f911ca7ea3818715c64308bfa63632c49c38e`
