# Bàn giao BOM Renderer — 2026-11-23

Luồng hiện tại: [private GitHub Release + token read-only + một lệnh PuTTY](BOM_PRIVATE_TOKEN_DEPLOY_20261123.md).
Không dùng hướng dẫn Editor/WinSCP hoặc phát hành public cũ bên dưới cho gói hiện tại.

Gói này đã có bản kế tiếp: [NVENC simulcast480](BOM_SIMULCAST480_RELEASE_20261123.md).
Nội dung và checksum dưới đây mô tả gói OneClick cũ; không dùng cấu hình360p/health high-only cho bản mới.

Đã triển khai source, compile và build Linux x86_64 bằng Unity 6000.4.0f1.
Chưa kết nối/deploy production. Ubuntu, NVIDIA X11/NVENC, reboot, LiveKit và FE của bản mới cần kiểm chứng trên VM.

## Gói bàn giao

| Gói | Kích thước | Nội dung |
|---|---:|---|
| `Builds/BomRenderer-Linux-OneClick-20261123.zip` | 264.057.435 byte | Player + toàn bộ tools + README + manifest, 314 file |
| `Builds/BomRenderer-Tools-OneClick-20261123.zip` | 153.010 byte | 100 file tools/script/docs cùng bản Linux trên |
| `Builds/BomRenderer-EditorDeploy-OneClick-20261123.zip` | 38.752.489 byte | Giao diện Editor, source SSH và worker Windows tự chứa runtime |

SHA256 Linux:
`42f48106532c10c02aa4f64e10cd1a77214f7f94c87488c2b6a85aebddaa62bf`.

SHA256 Tools:
`907d9c16e4afbe5df080c8d8114035de105b4cca2de47479aab0d10913a4de40`.

SHA256 Editor Deploy:
`8c4b6b30535e71949d3e7fe856fb681ccb7a7103099f47095b9ac11c89359dab`.

Tools ZIP là gói đi kèm đúng Player này; không phải Player độc lập và không nên trộn vào bản đang chạy khác.
ZIP Editor giải nén vào gốc project để giữ cấu trúc `Assets/Editor` và `EditorTools/BomRendererDeploy`.
Trong workspace hiện tại giao diện/worker đã có sẵn, không cần giải nén lại.

**FFI trong Player là bootstrap, chưa có BOM policy/simulcast exports.**
Setup phải xác minh và tái dùng plugin NVENC hiện có, hoặc build plugin đúng source trên VM trước khi chạy.
Không chép bootstrap đè trực tiếp lên plugin production đang hoạt động; dùng staging của giao diện Deploy.

## Thay đổi chính

- `Assets/Editor/BomDeployPackaging*.cs`, `BomRendererBuild.cs`, `BomRendererBuildSceneProcessor.cs`:
  tự đóng gói toàn bộ tools/ZIP/manifest sau build Linux, kiểm tra file bắt buộc, loại credential trong scene copy;
  giữ scene nguồn và chỉ nhận graphical Player. Có kiểm tra ELF exports và Unix executable bits trong ZIP.
- `Assets/Editor/BomVpsDeployWindow*.cs`, `EditorTools/BomRendererDeploy/*`:
  menu **Tools → BOM Renderer → Deploy to VPS**, chọn host/port/user/key/passphrase/build/env;
  SSH/SFTP, xác minh host key, upload có resume/SHA256, staging/setup/start/health/rollback.
  Passphrase không lưu trong profile/file/arguments; worker không vào Player Linux.
- `Tools/BomRenderer/Deployment/*` và script quản lý:
  setup idempotent, nhận diện GPU theo capability, kiểm tra NVIDIA GL/Xauthority, giữ Pulse/PipeWire,
  kiểm tra ABI/policy/session, build khi cần, giám sát bằng systemd hoặc supervisor container,
  PID identity/global lock, health dựa trên frame thực và rollback.
- `Native/install-native-plugin.sh`, `verify-simulcast-plugin.py`, manifest native:
  backup ngoài toàn bộ Player, kiểm tra ABI v2/360p hoặc v1/480p được chọn rõ ràng;
  không rebuild vô ích khi native đã compile nhưng provider không mở được session.
- `LiveKitPublisher.Performance.cs`, `renderer.env.example`, launcher/updater:
  mặc định mới 1080p60/H264/high6500 kbps; env thực tế vẫn ưu tiên. Shader, VFX, gameplay, capture ring,
  encoder preset, Socket.IO, room, identity, audio và logic nhiều trận được giữ nguyên.
- Browser helper bổ sung kích thước decode, CSS scale/filter/transform và FPS/drop/freeze.
- Chuẩn hóa các script quản lý mới sang LF để chạy trên Linux; 20 script đã kiểm tra cú pháp.

Danh sách thay đổi theo baseline nằm ở `Logs/DeployUpgrade-20261123/changed-files.json`.
Baseline source đã giữ tại `Logs/DeployUpgrade-20261123/source-before`.

## Nguyên nhân đã xác nhận và giới hạn

Đã xác nhận từ source: backup cũ nằm trong Plugins; build cũ thiếu toàn bộ native tools;
mặc định high bitrate4500; vài wrapper mới lúc đầu dùng CRLF. Các vấn đề đóng gói/script trên đã sửa và kiểm tra local.

Chưa xác định duy nhất nguyên nhân FE mờ. Chưa có source FE hoặc phép đo decode1080/720/CSS/bandwidth đồng thời.
6500 kbps là cấu hình thử hợp lý trong khoảng6000–8000, không phải bằng chứng đã cải thiện hình ảnh.
Env cũ4500 được giữ nguyên; muốn tăng có chủ đích, dùng `setup-vps.sh --quality sharp` khi renderer đã dừng,
hoặc chọn private env đã chỉnh trong UI và xác nhận thay cấu hình của release mới.
WebRTC congestion control được giữ nguyên.

Không có benchmark FPS/độ nét trước-sau mới. Readback vẫn GPU→CPU RGBA, đổi I420 ở native CPU rồi upload CUDA;
không phải zero-copy. Build chọn OpenGLCore; dùng GPU NVIDIA/NVENC thực tế vẫn cần log trên VM.
Ba lớp chỉ được nhận là hoạt động khi có RID/frame tương ứng, không chỉ dựa vào cấu hình hoặc session probe.

## Kiểm thử thực hiện local

| Kiểm tra | Kết quả |
|---|---|
| Unity Linux Player + đóng ZIP tự động | PASS |
| Python3.10 fixtures/native transactions/deploy rollback/config safety | 54 test PASS |
| Combat/state/sequence + telemetry allocation .NET | 2.101 assertion PASS |
| Unity GPU readback ring trên Radeon/D3D11 local | 38 check PASS; không phải Linux/NVENC benchmark |
| Unity streaming / token / camera / audio handles | PASS |
| UI/streaming policy + HUD | 15 +124 check PASS |
| Unity deployment policy/package files | 24 check PASS |
| Bash syntax + LF | 20 file PASS |
| Tool source so với Player | 79 file khớp SHA256 |
| Native pipeline source/root copies | 19 file khớp manifest |
| ZIP CRC / per-file hash / JWT và private filename scan | PASS |
| Player assembly | Có default6500, async capture, encoder guard; không có SSH/UI Editor |
| SSH localhost | PEM/OpenSSH mã hóa, PPKv2, host-key accept/reject/change, SFTP +SHA256 PASS |

SSH localhost dùng protocol thật nhưng remote command handler giả lập. Không xác nhận setup/start trên Ubuntu thực.
PPKv3 được thư viện hỗ trợ; chưa kiểm thử riêng bằng key PPKv3 của VM.
Các báo cáo JSON/log nằm trong `Logs/DeployUpgrade-20261123`.

## Chạy trên VM

Hướng dẫn đầy đủ, yêu cầu quyền, thao tác build, cấu trúc release và rollback:
[BOM_ONE_CLICK_DEPLOY.md](BOM_ONE_CLICK_DEPLOY.md).

Luồng đề nghị: chọn build mới → **Tools → BOM Renderer → Deploy to VPS** → nhập SSH → chọn private env nếu VM mới
→ xác minh fingerprint → Deploy. VM cũ chưa có metadata quản lý phải dừng supervisor/renderer gốc trước lần chuyển đầu;
tool sẽ từ chối giành publisher với process không biết cơ chế restart.

Chạy thủ công trong thư mục mới đã có private env đúng, sau khi được phép bàn giao publisher:

```bash
cd /workspace/bom-renderer
sudo bash ./setup-vps.sh
sudo bash ./run-game.sh
sudo bash ./check-status.sh --wait 120
python3 Tools/BomRenderer/collect-vfx-performance.py --renderer-dir "$PWD" --seconds 60 --out logs/quality-60s
```

VM cần NVIDIA driver/passthrough phù hợp do provider cấp. Tool không cài/thay driver hoặc mở X11 bằng `xhost +`.
Systemd có tùy chọn boot recovery; container cần startup hook của provider. Cả hai cần kiểm thử trên host thực.
`healthy` xác nhận outbound hardware1080 có frame, không xác nhận FE nhận60 FPS.
`pending-media` cần viewer/subscriber và log mã hóa; không được coi là nghiệm thu thành công.

Nghiệm thu trên VM: NVIDIA graphics name, `NVIDIA H264 Encoder`, `hardwareEncoding=true`, high1920×1080,
RID720/360 nếu bật, FPS render/capture/submit/encode/decode cùng UTC, audio, p95/p99 và nhiều trận liên tiếp.
Chưa có các phép đo đó cho release mới: **PENDING VM VALIDATION**.
