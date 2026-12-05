# Deploy BOM Renderer: VPS có GPU NVIDIA

Candidate **v2026.12.04.1** — **PENDING_VM_VALIDATION**.
Repo và release đều PRIVATE. Đây là bản Linux graphical Player đã build ngày 04/12/2026.
Không cần Unity Editor, GitHub CLI, clone source hay WinSCP trên VPS.

## Máy phù hợp

- Ubuntu 22.04/24.04 x86_64, glibc >= 2.35, có GPU NVIDIA/driver do nhà cung cấp cài sẵn.
- GPU và container phải cho phép OpenGL hardware rendering và ba session H.264 NVENC đồng thời.
- RTX 3060/3080/3090/5060/5070 và biến thể Ti được kiểm tra theo capability; không khóa tên GPU.
- Setup không cài hoặc thay NVIDIA driver. Có thư viện NVENC không đồng nghĩa mở được session.
- FFI prebuilt dùng policy ABI1 + simulcast ABI2, low 480p; không compile native trên VPS.
- NVENC_REQUIRED: thiếu hardware encoder thì báo lỗi, không âm thầm chuyển OpenH264 hoặc single-layer.

## Token và cấu hình

Tạo GitHub **fine-grained PAT**, resource owner `s0nkate`, chỉ chọn repo `bom-renderer-deploy`:
**Contents: Read-only**, **Metadata: Read-only** tự động. Không cấp write, workflow, admin hoặc quyền repo source.
Đăng nhập VPS bằng PuTTY/SSH rồi chạy lệnh bên dưới. Token được hỏi ẩn, không dán token vào lệnh hoặc chat.
Lần đầu installer hỏi renderer token của Backend qua prompt ẩn; GitHub PAT và renderer token là hai credential khác nhau.

`BOM_RENDERER_ID=gpu1` dành cho VPS này. VPS khác dùng `gpu2` và lệnh handover riêng.
ID được giữ khi redeploy; không dùng cùng một ID trên hai VPS đang chạy.
Room `bom-arena-live`; identity `unity-bom-arena-live-gpu1`; video `battle-camera`; audio `battle-audio`.
Hai renderer vẫn render/publish; Backend quyết định YOU/OTHER.

## Cài bằng một lệnh

<!-- PINNED-COMMAND -->

```bash
$( [ "$(id -u)" = 0 ] || printf sudo ) bash -c 'set +x; set +a; set -euo pipefail; umask 077; if ! command -v curl >/dev/null; then s=$SECONDS; while lslocks -n -o PATH | grep -Eq "^/var/(lib/dpkg/|lib/apt/lists/|cache/apt/archives/)"; do ((SECONDS-s<900)) || exit 1; sleep 2; done; [[ -z "$(dpkg --audit)" ]] || exit 1; apt-get -o DPkg::Lock::Timeout=900 update; p=$(apt-get -s install --no-install-recommends curl); ! grep -Eq "^(Inst|Remv|Conf) (nvidia-|libnvidia-|cuda-drivers|linux-(image|headers|modules|kvm|generic))" <<< "$p" || exit 1; apt-get -o DPkg::Lock::Timeout=900 install -y --no-install-recommends curl; fi; d=$(mktemp -d /tmp/bom-private.XXXXXXXX); trap '"'"'unset tok; rm -f -- "$d/bootstrap.sh"; rmdir -- "$d"'"'"' EXIT; IFS= read -r -s -p "GitHub fine-grained PAT (deploy repo only, Contents read): " tok </dev/tty; printf "\n" >/dev/tty; [[ "$tok" =~ ^github_pat_[A-Za-z0-9_]{20,501}$ ]] || exit 1; c=$(curl -q -fsS --proto "=https" --tlsv1.2 --header @/dev/fd/4 -o "$d/bootstrap.sh" -w "%{http_code}" "https://api.github.com/repos/s0nkate/bom-renderer-deploy/contents/bootstrap.sh?ref=3ae48971eeab25c7366b03f946a5e29c5455b120" 4< <(printf "Authorization: Bearer %s\nAccept: application/vnd.github.raw+json\nX-GitHub-Api-Version: 2026-03-10\n" "$tok")); [[ "$c" == 200 ]] || exit 1; printf "%s  %s\n" "05e1a8eeb22ba1487b0ab733f7a201ca45c901c5b58ea0a788177781c977383b" "$d/bootstrap.sh" | sha256sum -c -; exec 3< <(printf "%s" "$tok"); unset tok; bash "$d/bootstrap.sh" --token-fd 3 --repository "s0nkate/bom-renderer-deploy" --version "v2026.12.04.1" --archive-sha256 "18b3c01a78a8af551992580031b43ab3b1a3f4e25d4fdb3a1b50e322385f9b4c" --root "/workspace/bom-renderer" --renderer-id gpu1; exec 3<&-'
```

Archive SHA256: 18b3c01a78a8af551992580031b43ab3b1a3f4e25d4fdb3a1b50e322385f9b4c.
<!-- /PINNED-COMMAND -->

Lệnh pin commit bootstrap và checksum ZIP; tải qua GitHub REST API có xác thực, xóa credential tạm trước setup.
Installer chờ APT lock tối đa 900 giây, không xóa lock hoặc kill unattended-upgrades.
Nó cài userspace dependencies, chuẩn bị X11/XAUTHORITY/audio, giữ workaround
`SDL_IM_MODULE=none XMODIFIERS=@im=none`, kiểm tra ABI/NVENC, rồi start và health check.
VM có systemd dùng service; container dùng supervisor detached, cần startup hook của nhà cung cấp để tự chạy sau reboot.
Đóng PuTTY không dừng renderer. Không thêm `-nographics` hoặc dùng Dedicated Server.
Nếu thư mục cũ chưa được quản lý bởi installer, dừng supervisor cũ và xem hướng dẫn takeover; không xóa thư mục.

## Profile và kiểm tra

| Layer | Kích thước | FPS target | Bitrate target |
|---|---|---:|---:|
| High | 1920×1080 | 60 | 6500 kbps |
| Medium | 1280×720 | 60 | 2500 kbps |
| Low | 854×480 | 60 | 1000 kbps |

Bitrate chịu WebRTC congestion control. Cấu hình không chứng minh FPS thực hoặc ba layer đang hoạt động.

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
sudo tail -F /workspace/bom-renderer/logs/Player.log
nvidia-smi
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py --renderer-dir /workspace/bom-renderer --seconds 60 --out /tmp/bom-gpu-60s
```

Mở FE giữ viewer subscribed trong lúc đo. Cần log GPU NVIDIA, `EncoderBackendNvenc`,
`hardwareEncoding=true`, encoder NVIDIA H264, và **ba RID khác nhau trong cùng đợt stats**:
1920×1080, 1280×720, 854×480 với encoded/sent counters tăng.
So sánh `renderFps`, `captureFps`, `ffiSubmittedFps`, encode/outbound FPS từng RID và FE decoded/rendered FPS.
ABI/session probe hoặc status healthy không chứng minh giữ 60 FPS khi combat.

## Redeploy và rollback

Chạy lại đúng lệnh pinned; config riêng, renderer ID và credential hiện có được giữ.
Release ở `/workspace/bom-renderer.releases`; state/log ở `.shared`; installer không dọn bản cũ.
Nếu activation thất bại, transaction phục hồi bản trước. Nếu bản mới chạy nhưng hiệu năng kém,
chạy lại **lệnh pinned của GPU release trước** với cùng ID để rollback qua installer.
Không thay native plugin lẻ, trộn gói CPU hoặc sửa symlink khi service vẫn chạy.
Đọc `/workspace/bom-renderer.shared/release.json` để xác định bản current/previous.

Kiểm tra local đã xác nhận checksum, compiled exports/ABI và bộ công cụ. Runtime NVIDIA/LiveKit,
audio, failover và FPS combat của candidate này vẫn **PENDING_VM_VALIDATION**.
