# Vast.ai GPU + audio — rollout 2026-11-13

Thư mục hiện tại: /workspace/bom-renderer. Không có SSH trong phiên làm việc này.
Các lệnh dưới chạy dưới đúng user đang sở hữu X11/VirtualGL của renderer.

## Build và file deploy

Tất cả thay đổi C#, SDK hooks, status English và profile yêu cầu build lại Linux x86_64 Player.
Bản release đã được tạo tại Builds/BomRenderer-Linux-Streaming-20261113 trong phiên 2026-11-13.
Archive cùng tên .zip là bộ deploy; SHA256SUMS trong bộ build kiểm tra các file runtime/helper/docs.
Chạy Tools → Streaming → BOM → Validate GPU and Game Audio (Offline), sau đó Build Linux Renderer.
Menu build hai scene LoadingScene/BattleScene, Player subtarget, OpenGL Core và native plugin ELF x86_64.
Không chọn Dedicated Server, không -nographics. Bản Diagnostic dành cho lấy stack, không dùng để benchmark release FPS.
Menu GraphicsScope chỉ thay PlayerSettings trong phạm vi build rồi khôi phục cấu hình máy phát triển.

Upload toàn bộ output: BomRenderer.x86_64, UnityPlayer.so, *_Data, native plugins, launchers và audit JSON.
Không cần upload thư mục *_BurstDebugInformation_DoNotShip; archive deploy đã loại phần này.
Không copy riêng executable/.so/C#; cần giữ cùng bộ binary. Credential chỉ cấu hình trên host.
Giữ bản cũ ở /workspace/bom-renderer-previous trước khi rollout; dừng process bằng supervisor hiện có.
Không tự dùng systemctl trong container không có systemd.

## GPU và X11

Kiểm tra trong container:

```bash
cd /workspace/bom-renderer
nvidia-smi --query-gpu=name,driver_version --format=csv
ldconfig -p | grep -E 'libGLX_nvidia|libnvidia-encode|libcuda'
xdpyinfo -display :20 >/dev/null
DISPLAY=:20 glxinfo -B
```

Display :20 là display người dùng đã báo; XAUTHORITY phải trỏ file có thật của session/user đó.
Nếu glxinfo báo llvmpipe/softpipe, chưa có hardware GL phù hợp dù nvidia-smi vẫn thấy RTX 3060.
Unity sẽ log softwareDetected=true và từ chối publish; code không sửa driver hoặc chọn GPU hộ host.

Nếu :20 là display 2D/Xvfb và VirtualGL đã được cài/cấu hình:

```bash
/opt/VirtualGL/bin/eglinfo -e
DISPLAY=:20 vglrun -d egl0 glxinfo -B
```

Chỉ dùng egl0 nếu kết quả enumeration xác nhận đó là NVIDIA GPU cần dùng.
Nếu GPU nằm ở EGL index khác, thay đúng index. Với GLX backend, dùng display NVIDIA thật, ví dụ :0
chỉ khi host đã có X server NVIDIA ở đó. Không tạo X server/đổi driver mù trên host đang hoạt động.
Tham khảo [VirtualGL configuration](https://github.com/VirtualGL/virtualgl/blob/main/doc/advancedconfig.txt).

Trong renderer.env, sau khi probe NVIDIA thành công:

```bash
DISPLAY=:20
BOM_RENDERER_DISABLE_IME=1
BOM_RENDERER_USE_VIRTUALGL=1
BOM_RENDERER_VGL_DISPLAY=egl0
LIVEKIT_REQUIRE_HARDWARE=1
```

Đặt USE_VIRTUALGL=0 nếu GL trực tiếp trên :20 đã báo NVIDIA và Unity chạy tốt.
Launcher vẫn giữ SDL_IM_MODULE=none, XMODIFIERS=@im=none và dùng -force-glcore.
Build này chỉ dùng GL Core; muốn thử Vulkan cần build khác có Vulkan, display/driver validation khác, không qua vglrun.

Ở bước tạo container/Vast template, cần NVIDIA driver capabilities phù hợp:
`compute,utility,graphics,display,video`. graphics/display cho GL/X11, video cho NVENC.
Chỉ export biến này trong một container đã chạy không tự mount thêm driver libraries.
Xem [NVIDIA Container Toolkit](https://docs.nvidia.com/datacenter/cloud-native/container-toolkit/latest/docker-specialized.html).

## Audio không có thiết bị vật lý

Unity Audio phải được bật; AudioListener active, AudioListener.volume > 0, nhạc/SFX không bị mute trong mixer.
Không đặt -nosound. Trên Ubuntu cài công cụ nếu chưa có (root hoặc sudo theo quyền host):

```bash
apt-get update
apt-get install -y pulseaudio pulseaudio-utils libasound2-plugins mesa-utils x11-utils sysstat
```

Nếu host đã có PulseAudio/PipeWire sink hoạt động cho user renderer, dùng sink đó và kiểm tra pactl.
Nếu không có, tạo PulseAudio private + null sink (không mở TCP), dưới cùng user renderer:

```bash
cd /workspace/bom-renderer
mkdir -p audio-runtime logs
chmod 700 audio-runtime
pulseaudio -n --daemonize=yes --exit-idle-time=-1 --use-pid-file=no \
  --log-target=file:/workspace/bom-renderer/logs/pulse.log \
  --load="module-native-protocol-unix socket=/workspace/bom-renderer/audio-runtime/native auth-anonymous=1" \
  --load="module-null-sink sink_name=bom_stream rate=48000 channels=2 channel_map=front-left,front-right"
export PULSE_SERVER=unix:/workspace/bom-renderer/audio-runtime/native
export PULSE_SINK=bom_stream
pactl info
pactl list short sinks
```

Socket được giới hạn bởi thư mục 0700; chỉ renderer user truy cập. Không trỏ user khác vào socket private này.
Nếu PulseAudio từ chối policy/user/container, đọc pulse.log và sửa môi trường host; không bỏ lỗi để báo audio thành công.
Không cần systemd hoặc microphone. Null sink giữ audio output/DSP clock; tap lấy mix trong Unity trước thiết bị vật lý.
Ghi PULSE_SERVER/PULSE_SINK thật vào renderer.env để launcher và game dùng cùng server.
Nếu FMOD chỉ chọn ALSA, cấu hình ALSA pulse plugin cho user theo distro; xác minh callbacks Unity sau khi chạy.

BE giữ nguyên endpoint POST/auth/body, nhưng JWT publisher cần:

```json
{"canPublish":true,"canPublishSources":["camera","microphone"],"canSubscribe":false}
```

Đây là phần grant bổ sung; vẫn cần roomJoin/room/identity/expiry hiện tại.
Kiểm tra từ máy phát triển ngày 2026-11-13 đã nhận HTTP 200 và quyền camera + microphone;
không cần đổi BE nếu credential trên VPS cũng nhận grant này.
FE subscribe battle-camera và battle-audio từ unity-bom-arena-live; attach audio riêng, có nút bật tiếng theo autoplay policy.
LiveKit SourceMicrophone là phân loại track; Unity không đọc microphone trên VPS.

## Chạy baseline và đo

renderer.env baseline:

```bash
LIVEKIT_VIDEO_WIDTH=1280
LIVEKIT_VIDEO_HEIGHT=720
LIVEKIT_VIDEO_FPS=30
LIVEKIT_VIDEO_BITRATE_KBPS=2000
LIVEKIT_VIDEO_CODEC=VP8
LIVEKIT_VIDEO_ENCODER=AUTO
LIVEKIT_AUDIO_ENABLED=1
```

Chạy bằng launcher/supervisor hiện có, chỉ một instance:

```bash
cd /workspace/bom-renderer
chmod +x BomRenderer.x86_64
bash ./observe-renderer.sh
```

Ở terminal khác:

```bash
cd /workspace/bom-renderer
bash ./inspect-renderer-gpu.sh
tail -f logs/Player.log | grep --line-buffered -E 'StreamingPerf|StreamingWebRTC|Audio.Published|step=Graphics'
```

Đo GPU/CPU ngoài Unity, chạy các lệnh riêng theo nhu cầu:

```bash
nvidia-smi dmon -s u -d 1 -c 60
nvidia-smi pmon -s u -c 10
pidstat -p "$(pgrep -n -f '^/workspace/bom-renderer/BomRenderer.x86_64')" 1 60
```

Không coi GPU render được xác nhận chỉ vì nvidia-smi thấy card: cần Unity step=Graphics báo NVIDIA,
OpenGL Core và process đang dùng GPU. Không coi ffiSubmittedFps là published/viewer FPS.
StreamingWebRTC lần đầu/field thiếu có n/a. Xem sentFps/encodedFps và browser Playback FPS cùng lúc.
Viewer local có Enable game audio; nghe nhạc + impact và đối chiếu animation để kiểm tra A/V sync.

## NVENC và giai đoạn 60 FPS

Sau khi baseline ổn định, thử một biến mỗi lần, giữ build cũ để rollback:

```bash
LIVEKIT_VIDEO_CODEC=H264
LIVEKIT_VIDEO_ENCODER=NVENC
```

Restart renderer bằng supervisor, không chạy instance thứ hai. Giữ bitrate 2 Mbps để so sánh encode CPU/latency.
Xác minh encoder implementation trong StreamingWebRTC/native log và NVENC activity của đúng process.
Nếu encoder không có hoặc lỗi publish, quay về VP8/AUTO; không thay random native .so.
Khi 30 FPS đạt qua vài trận, đổi LIVEKIT_VIDEO_FPS=60 và đo lại tối thiểu 5 phút.
2 Mbps có thể giảm chất lượng ở 720p60 nhiều chuyển động; chỉ tăng bitrate sau khi đo mạng/encoder/viewer.

Checklist nghiệm thu: 30/60 FPS thực ở cả render/capture/sent/viewer, drop/GC không tăng đột biến,
audio queue không tăng theo thời gian, không có capture-gap kéo dài; nghe đúng nhạc/SFX/impact.
Cho chạy nhiều trận nối tiếp, late viewer nhận live hiện tại, test reconnect rồi kiểm tra chỉ một video + một audio track.
Thử ngắt mạng có kiểm soát bằng cơ chế host hiện có; không sửa firewall/Socket.IO production để tạo test.

## Rollback

Nếu chỉ lỗi audio, đặt LIVEKIT_AUDIO_ENABLED=0 và restart renderer bằng supervisor.
Nếu lỗi NVENC, đặt LIVEKIT_VIDEO_CODEC=VP8, LIVEKIT_VIDEO_ENCODER=AUTO và restart.
Nếu lỗi bản build: dừng renderer mới, giữ logs, đổi nguyên thư mục build về bản bom-renderer-previous,
khôi phục renderer.env/config tương ứng và start bằng supervisor cũ. Không trộn *_Data/.so giữa hai bản.
Giữ credential ở host, không chép chúng vào archive/repository/log. Không restart Unity giữa các trận bình thường.
