# Tích hợp hợp đồng Unity cập nhật 2026-11-14

Đã đọc và diff đầy đủ `D:/Dowload_D/UNITY_INTEGRATION (1).md` với tài liệu cũ.
Phần mới: reconnect vô hạn, 3 lớp video, audio, HUD 16:9 và supervisor trong Vast.ai.
Giữ nguyên luật battle, chia tổng damage theo contact thực, pool vũ khí, nhãn trạng thái tiếng Anh,
Socket.IO auth, token endpoint, room và tên track. Không thêm lại VFX hiệu ứng phụ.

## Trạng thái chính xác

| Phần | Kết quả |
|---|---|
| Socket reconnect | Đã triển khai; fixture transport thật nhận 502 rồi transport close, tự nối lại |
| Replay | Sau nối lại emit `current`, role RENDERER, afterSequence 42 thay vì reset 0 |
| LiveKit retry | Mặc định vô hạn; 1/2/5/10/15 giây, token mới mỗi full join; lỗi auth/config dừng |
| Audio | Giữ source game mix `battle-audio`, không đổi microphone permission hay PipeWire |
| HUD | Giữ thanh máu cũ, tăng tên/số HP theo khung 1080; giữ dải dưới cho web |
| Supervisor | Có file cấu hình; chưa cài trên VPS |
| Custom simulcast | Đã viết Unity bridge + Rust extension + script build; chưa build native Linux |
| Ba lớp NVENC trên VPS | Chưa nghiệm thu; không được coi là đã hoạt động |

File chính thay đổi: WebSocketManager.cs/.Bom.cs/.Reconnect.cs; LiveKitPublisher.cs/.Connection.cs/
.Performance.cs/.Video.cs/.Statistics.cs/.Credentials.cs/.Simulcast.cs; BomArenaHud.cs/.Layout.cs;
BomRendererBuild.cs, BomContractValidation.cs, BomStreamingLocalTest.Run.cs, LiveKitPublisherValidation.cs;
launcher/env/updater/test host, supervisor conf và thư mục Native. Các file .cs mới có .meta tương ứng.
Không chỉnh scene, prefab, GameManager, clip hoặc asset vũ khí.

## Socket và LiveKit

Socket.IO client trong project có vòng retry riêng hữu hạn và có thể thử liên tục trước HTTP 502.
Trong BOM mode, tắt vòng đó và chỉ dùng một vòng retry do Unity quản lý. Mỗi attempt dùng socket mới,
không giữ transport hỏng, không tạo vòng chạy trùng. Mọi lần Connected đều resubscribe.
Giữ match/sequence khi mất kết nối. Match mới vẫn do snapshot/event quyết định như trước.
Close handshake được giới hạn hai giây rồi dispose transport để tránh chặn retry vô thời hạn.

Lỗi `Valid Socket.IO credentials are required` dừng retry cho tới khi sửa credential/restart.
Không log credential/JWT. 502/transport close không được coi là lỗi auth.
Socket và LiveKit có vòng đời độc lập; không dừng Unity sau MATCH_ENDED.

LiveKit trong BOM mode mặc định maxReconnectAttempts=0, delay tối đa 15 giây. Các biến runtime:

```ini
LIVEKIT_MAX_RECONNECT_ATTEMPTS=0
LIVEKIT_MAX_RECONNECT_DELAY_SECONDS=15
LIVEKIT_VIDEO_SIMULCAST=auto
```

401/403/room/identity sai và vi phạm NVENC requirement vẫn là lỗi cấu hình cần xử lý, không retry dồn dập.

## Vì sao cần native extension

Unity SDK 2.1.1 và FFI v0.13.2 chỉ expose Simulcast, không expose custom lower layers qua protobuf.
Core Rust có `TrackPublishOptions.simulcast_layers`, nhưng FFI conversion đặt nó về default.
Chỉ bật Simulcast=true không bảo đảm 1080/720/480 và cùng FPS.

Đã thêm source extension `Tools/BomRenderer/Native/bom_simulcast.rs` và patcher áp đúng tag v0.13.2.
Export `livekit_bom_simulcast_v1` là API BOM mới được triển khai trong file đó, không phải API SDK giả định.
Không sửa proto/generated C# hay thay native binary đang cài.
Unity gọi export để kiểm tra capability và đặt hai preset dưới bằng API core có thật.
HIGH dùng VideoEncoding hiện có. Cả ba lấy cùng FPS:

| Lớp | Target | Kbps 30 FPS | Kbps 60 FPS |
|---|---|---:|---:|
| HIGH / f | 1920×1080 | 4500 | 6000 |
| MEDIUM / h | 1280×720 | 2500 | 3500 |
| LOW / q | 854×480 | 1000 | 1400 |

Encoder có thể căn chỉnh chiều rộng LOW; kiểm tra kích thước encode thực tế trong stats.
Chỉ một track `battle-camera`, chung capture/timestamp, không tạo ba trận hoặc ba video track.
Native adapter tạo các encoder cần thiết cho simulcast; uplink cần tổng bitrate các lớp.
Giữ room `bom-arena-live`, identity `unity-bom-arena-live`, audio `battle-audio` và stream group `battle-av`.

`auto`: có extension thì chuyển cửa sổ/capture sang 1920×1080 và publish ba lớp; thiếu thì giữ profile một lớp,
log rõ chưa đạt nghiệm thu 3 chất lượng. `1`: bắt buộc extension, thiếu thì từ chối publish với lỗi rõ ràng.
`0`: chủ động dùng profile một lớp. Không giả vờ đạt simulcast khi dùng binary stock.

## Build và deploy

1. Build Player bằng Tools -> Streaming -> BOM -> Build Linux Renderer (Unity 6000.4.0f1, Linux Mono x64).
2. Upload toàn bộ output, giữ cấu hình/token riêng. Không dùng build Dedicated Server, -nographics hoặc -nosound.
3. Chạy updater bên host để thêm cấu hình retry, giữ auth/XAUTHORITY/PULSE và lựa chọn simulcast đã có:

```bash
cd /workspace/bom-renderer
python3 update-renderer-env.py --path renderer.env
```

4. Upload riêng `Tools/BomRenderer/Native` tới `/workspace/bom-native-tools`. Không cần chép source Rust vào Player.
   Trên Linux build host cần Rust/cargo, clang 21+, cmake, pkg-config, build-essential,
   protobuf-compiler, libglib2.0-dev, libclang-dev, libc6-dev, libjpeg-turbo8-dev,
   CUDA toolkit headers và quyền tải dependencies.
   Không cài kernel driver mới đè driver của container. Giữ driver/runtime libraries từ NVIDIA host.
   Display X11 cần hỗ trợ khung 1920×1080; kiểm tra `DISPLAY=:20 xdpyinfo` trước khi bật profile mới.

```bash
cd /workspace/bom-native-tools
export CC=clang-21
export CXX=clang++-21
export CUDA_HOME=/usr/local/cuda
bash build-linux-ffi.sh
```

Script pin tag v0.13.2, test Rust module, build thư viện và kiểm tra symbol. Chưa chạy script này trong phiên Windows.
Nếu thiếu compiler/toolkit, bổ sung trên Linux build host trước; không coi Python patch test là native compile.

5. Dừng renderer, backup plugin, cài .so theo Native/README.md. Giữ nguyên .meta nếu cài vào source SDK rồi build lại.
   Có thể thay .so đúng ABI trong output sau khi dừng player; code bridge đã có trong Player mới.
   Đặt `LIVEKIT_VIDEO_SIMULCAST=1` trong renderer.env sau khi native extension đã cài, rồi restart.
   Token endpoint và FE không cần đổi room/tên track.

## Supervisor trong Vast.ai

Tạo thư mục logs, kiểm tra supervisor đang chạy và include directory thật. Với cấu hình chuẩn:

```bash
cd /workspace/bom-renderer
mkdir -p logs
supervisorctl status
cp bom-renderer.supervisor.conf /etc/supervisor/conf.d/bom-renderer.conf
supervisorctl reread
supervisorctl update
supervisorctl status bom-renderer
```

Đặt `user=` trong conf theo đúng user/display/audio session đang chạy tốt nếu supervisord chạy bằng root.
Không đoán tên user. Supervisor không tự tạo DISPLAY, EGL hoặc PipeWire/Pulse sink.
Giữ DISPLAY=:20, VirtualGL egl0, SDL_IM_MODULE=none và XMODIFIERS=@im=none qua env/launcher hiện có.
Đảm bảo supervisord được container entrypoint khởi chạy; autostart chỉ có tác dụng sau khi supervisord chạy.
Không bật hai supervisor/process cùng lúc; launcher giữ khóa instance trong thư mục deploy.

## Kiểm chứng trên VPS

```bash
cd /workspace/bom-renderer
bash inspect-renderer-gpu.sh
grep -E 'step=Simulcast|\[StreamingWebRTC\]|\[BOM Socket\]' logs/Player.log | tail -n 60
```

Cần nativeReady=True, Simulcast=true trong publication, ba RID f/h/q với actual width/height/FPS/bitrate,
encoder NVIDIA H.264 và hardwareEncoding=true. Không chỉ nhìn requestedEncoder hoặc menu web.
Đo vài phút với viewer và đủ mạng uplink; thử Auto/1080/720/480, audio và late join.
Thử BE restart, mất mạng 30 giây, nhiều trận liên tiếp, kill Player dưới supervisor.
Các phép thử production này chưa được thực hiện trong phiên local.

Để lặp lại fixture local: chạy `python3 Tools/BomRenderer/tests/socket_fixture.py`, rồi menu
Tools -> Streaming -> BOM -> Validate Contract Reconnect (Loopback Fixture). Fixture chỉ bind 127.0.0.1.
Chế độ auth dùng `--auth-reject` và request file `Temp/BomContractValidation.request` có nội dung `auth`.
Đóng fixture cũ trước khi chuyển case; không chạy fixture hoặc bộ validator trên Player production.

FE đang có CSS scaleY(-1) theo tài liệu. Không tự sửa FE hoặc đảo ảnh thêm trong lần này.
Đối chiếu video thật trên VirtualGL; chỉ gỡ CSS khi đã xác nhận publisher phát đúng chiều.

## Bàn giao §9 và rollback

Mapping/contact/thời lượng 22 dòng (A/B × 10 slot + Ultimate) đã được export qua BomRendererValidation.
Pool nhiều animation/vũ khí và cách chia tổng damage theo contact vẫn giữ; xem Docs/BOM_WEAPON_PROTOCOL.md
và Docs/BomWeapons. Tài liệu mới không thay đổi các tùy chỉnh đã yêu cầu về damage/status VFX.

Rollback: dừng supervisor program, khôi phục toàn bộ release cũ và plugin cũ cùng cấu hình riêng rồi start lại.
Nếu chỉ tắt profile mới, đặt LIVEKIT_VIDEO_SIMULCAST=0 và dùng 720p single-layer đã kiểm thử trước đó.
Kết quả kiểm tra local được lưu trong BOM_CONTRACT_VALIDATION.json; native build/NVIDIA/FE còn chờ Linux host.
