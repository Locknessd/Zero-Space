# BOM Renderer AUTO — một gói cho VPS NVIDIA và VPS CPU

Candidate v2026.12.04.3 — **PENDING_VM_VALIDATION**.
Cùng một Unity graphical Linux Player và một FFI dual-mode; không cần build/tải hai bản Unity.
Repo, ZIP và native/deployment tools tiếp tục PRIVATE.

## Cơ chế chọn

- `BOM_RENDERER_DEVICE=AUTO` (mặc định): setup phát hiện NVIDIA được expose vào VM/container.
- Có NVIDIA: bắt buộc NVIDIA OpenGL + H.264 NVENC, kiểm tra ba NVENC sessions; lỗi driver/GL/NVENC thì báo lỗi.
- Không có NVIDIA: Mesa llvmpipe trên Xvfb + OpenH264 software; không cần CUDA/NVIDIA hoặc micro vật lý.
- Có thể đặt `BOM_RENDERER_DEVICE=GPU` hoặc `CPU` trong renderer.env nếu cần chọn rõ ràng.
- Setup ghi `BOM_RENDERER_VARIANT=GPU/CPU`, kiểm tra mode tương ứng trước khi start.
  Dùng launcher/installer đi kèm; chạy thẳng executable không thực hiện bước chọn display/driver/encoder này.
  Không tự đổi mode khi đang đánh hoặc reconnect. Muốn đổi mode: stop, sửa lựa chọn nếu cần, chạy setup rồi start.
- Tên `gpu1`, `gpu2` chỉ là renderer ID; không quyết định chọn GPU hay CPU. ID/auth/audio được giữ khi redeploy.

Target chung: H.264, 1080p/720p/854×480, 60 FPS, 6500/2500/1000 kbps theo congestion control.
CPU-only khó đạt 1080p60 với đồ họa cao; gói AUTO không bảo đảm FPS nếu CPU không đủ mạnh.
NVENC hiện diện/ABI load thành công chưa chứng minh ba RID thật hoặc FE 60 FPS.

## Cài private bằng một lệnh

Ubuntu 22.04/24.04 x86_64, glibc >= 2.35. Với GPU, driver do nhà cung cấp cài và expose sẵn.
Installer không thay NVIDIA driver. Không cần Unity Editor, source clone, GitHub CLI hoặc WinSCP.
Tạo fine-grained GitHub PAT chỉ cho repo `s0nkate/bom-renderer-deploy`: Contents Read-only và Metadata Read-only.
Nhập PAT tại prompt ẩn; renderer token Backend được hỏi ở prompt ẩn riêng khi cài mới.

<!-- PINNED-COMMAND -->

```bash
$( [ "$(id -u)" = 0 ] || printf sudo ) bash -c 'set +x; set +a; set -euo pipefail; umask 077; if ! command -v curl >/dev/null; then s=$SECONDS; while lslocks -n -o PATH | grep -Eq "^/var/(lib/dpkg/|lib/apt/lists/|cache/apt/archives/)"; do ((SECONDS-s<900)) || exit 1; sleep 2; done; [[ -z "$(dpkg --audit)" ]] || exit 1; apt-get -o DPkg::Lock::Timeout=900 update; p=$(apt-get -s install --no-install-recommends curl); ! grep -Eq "^(Inst|Remv|Conf) (nvidia-|libnvidia-|cuda-drivers|linux-(image|headers|modules|kvm|generic))" <<< "$p" || exit 1; apt-get -o DPkg::Lock::Timeout=900 install -y --no-install-recommends curl; fi; d=$(mktemp -d /tmp/bom-private.XXXXXXXX); trap '"'"'unset tok; rm -f -- "$d/bootstrap.sh"; rmdir -- "$d"'"'"' EXIT; IFS= read -r -s -p "GitHub fine-grained PAT (deploy repo only, Contents read): " tok </dev/tty; printf "\n" >/dev/tty; [[ "$tok" =~ ^github_pat_[A-Za-z0-9_]{20,501}$ ]] || exit 1; c=$(curl -q -fsS --proto "=https" --tlsv1.2 --header @/dev/fd/4 -o "$d/bootstrap.sh" -w "%{http_code}" "https://api.github.com/repos/s0nkate/bom-renderer-deploy/contents/bootstrap.sh?ref=3ae48971eeab25c7366b03f946a5e29c5455b120" 4< <(printf "Authorization: Bearer %s\nAccept: application/vnd.github.raw+json\nX-GitHub-Api-Version: 2026-03-10\n" "$tok")); [[ "$c" == 200 ]] || exit 1; printf "%s  %s\n" "05e1a8eeb22ba1487b0ab733f7a201ca45c901c5b58ea0a788177781c977383b" "$d/bootstrap.sh" | sha256sum -c -; exec 3< <(printf "%s" "$tok"); unset tok; bash "$d/bootstrap.sh" --token-fd 3 --repository "s0nkate/bom-renderer-deploy" --version "v2026.12.04.3" --archive-sha256 "79c35f24d9ae81467b74287af6b4c85a9fc543cc3257d26fe440c40032f4f1dd" --root "/workspace/bom-renderer" --renderer-id gpu1; exec 3<&-'
```

Archive SHA256: 79c35f24d9ae81467b74287af6b4c85a9fc543cc3257d26fe440c40032f4f1dd.
<!-- /PINNED-COMMAND -->

Installer chờ APT lock an toàn, chọn device, chuẩn bị display/XAUTHORITY/audio, xác minh FFI rồi start service.
Giữ `SDL_IM_MODULE=none XMODIFIERS=@im=none`. Không dùng Dedicated Server, `-nographics` hoặc `-nosound`.
Systemd/supervisor giữ process sau khi ngắt PuTTY; container cần startup hook của provider để phục hồi sau reboot.
Không dùng chung một renderer ID trên hai VPS. Room/identity/track và BE YOU/OTHER không đổi.

## Vận hành

```bash
sudo bash /workspace/bom-renderer/check-status.sh --wait 120
sudo bash /workspace/bom-renderer/restart-game.sh
sudo tail -F /workspace/bom-renderer/logs/Player.log
python3 /workspace/bom-renderer/Tools/BomRenderer/collect-vfx-performance.py --renderer-dir /workspace/bom-renderer --seconds 60 --out /tmp/bom-auto-60s
```

Setup có log `Renderer Selection ... selected=GPU/CPU`; launcher có `selectedDevice=GPU/CPU`.
GPU acceptance: NVIDIA H264, EncoderBackendNvenc, hardwareEncoding=true.
CPU acceptance: llvmpipe, OpenH264, EncoderBackendSoftware, hardwareEncoding=false.
Cả hai phải có ba RID khác nhau cùng đợt stats, dimensions/counters đúng 1920×1080 / 1280×720 / 854×480,
audio hoạt động và FPS encode/outbound được đối chiếu FE decoded/rendered trong combat.

## Rollback

Installer giữ release cũ và tự phục hồi nếu activation lỗi.
Nếu cần rollback sau khi đã chạy, dùng lệnh pinned của candidate GPU/CPU trước phù hợp với host và cùng renderer ID.
Không trộn plugin/profile, xóa `.shared` hoặc sửa symlink khi service đang chạy.
Không ghi PAT/renderer token vào lệnh, log hoặc Git.

Runtime trên NVIDIA VPS, CPU-only VPS và LiveKit/FE vẫn **PENDING_VM_VALIDATION**.
