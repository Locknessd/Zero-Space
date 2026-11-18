# Điều tra Player shutdown và HTTP 503 — 2026-11-12

## Bằng chứng và giới hạn

- Trace người dùng gửi xác định exception trong CharacterCombat.ResetCombat, từ GameManager.OnDisable.
- Physics cleanup, Input Shutdown và CodeReloadManager destroyed sau đó cho thấy engine đang dọn dẹp.
  Chưa biết nguồn yêu cầu thoát; không coi exception cleanup là nguyên nhân Player thoát.
- Player.log được người dùng báo cập nhật cuối 2026-11-12 11:22:23 UTC (18:22:23 UTC+7).
- Unity mới được báo retry publisher-token với HTTP 503. Retry loop không gọi Quit hay dừng battle.
- Snapshot ENDED chỉ cập nhật trạng thái/kết quả trận; source xử lý không yêu cầu Player thoát.
- Chưa có lệnh chạy thực tế, exit code, signal sender hoặc supervisor log từ Vast.ai.
- Repo https://github.com/eragondr/BOM-BE-WEB/ chưa đọc được; git yêu cầu credential.
  Không có source BE local hoặc quyền truy cập máy/log BE trong phiên này.
  Vì vậy chưa kiểm tra được log BE đúng thời điểm 503 hay guard trả STREAM_UNAVAILABLE trong code đang deploy.

## Component gây exception và sửa tối thiểu đã có trong source

Receiver của GetComponentsInChildren là `this` CharacterCombat, không phải component TrumpWeaponManager trong array.
Binding Component.get_gameObject ném lỗi trước khi có array kết quả.
C# wrapper của fighter có thể còn tồn tại sau khi native object đã bị destroy; `?.` không bảo vệ trường hợp này.
Stack cũ chưa phân biệt leftCombat hay rightCombat.

- StopBomAction kiểm tra Unity bool cho hai fighter, VFX, camera và coroutine owner trước khi gọi native API.
- ResetCombat và ResetCombatKeepingServerDownPose có `if (!this) return;`.
- OnDisable vẫn dừng routine, bỏ đăng ký damage presentation và giữ flow reset cho đối tượng còn hợp lệ.
- Không bỏ reset khi actor còn sống, không thay HP/animation/V4, không chặn quit và không đổi scene flow.

Log mới ghi rõ `left/right=CLR-null`, `Unity-destroyed` hoặc `alive#<instanceID>` ở từng lifecycle callback.
Phải build/upload source mới; bản binary cũ không nhận bản sửa khi chỉ copy file C# lên VPS.

## Rà soát đường thoát và scene

Tìm trong toàn bộ file C# dưới Assets, gồm code game và package:

| Vị trí | Hành vi tìm thấy |
|---|---|
| Application.Quit/Unload, Environment.Exit/FailFast | Không có lời gọi trong source C# đã tìm |
| LiveKit Connection loop | Lỗi token chỉ log, cleanup và retry hoặc kết thúc task khi hết retry; không thoát Player |
| GameManager | Không tìm thấy lệnh tự disable/destroy GameManager trong các partial của nó |
| LoaddingManager.PreloadAndForward | LoadSceneAsync Single sang BattleScene; hủy loading manager khi Battle sẵn sàng |
| LoaddingManager.HidePanel | SetActive(false) trên loadingPanel, không gọi Quit |
| Template UISceneLoader, KillBox, EnemyWaveSystem | Có LoadScene/reload; không tham chiếu script trực tiếp trong hai scene |
| SDK FFIClient | Đăng ký Application.quitting để cleanup FFI; callback không phải lệnh yêu cầu thoát |
| run-renderer.sh | Không tự thêm -quit hoặc timeout cho player; chuyển nguyên argument được người chạy cung cấp |
| debug-linux-startup.sh | timeout chỉ bao xdpyinfo/xrandr/glxinfo/nvidia-smi, không bao Unity |

Kết quả tìm source không loại trừ OS signal, đóng cửa sổ X11, command line -quit, debugger hoặc supervisor.
Các script template chưa được xem là nguyên nhân shutdown. Không chỉnh chúng hoặc các scene.

## Instrumentation mới

BomRendererLifecycle được cài trước scene đầu khi renderer mode bật:

- Log UTC, PID, build GUID và marker `BOM_LIFECYCLE_20261112` để phân biệt binary đã cập nhật.
- Chỉ log sự hiện diện cờ -quit, không in command line/env.
- Theo dõi Application.wantsToQuit và Application.quitting.
  wantsToQuit luôn trả true; observer không trì hoãn hoặc hủy thoát.
- Theo dõi sceneLoaded/sceneUnloaded/activeSceneChanged, không load/unload scene.
- GameManager ghi riêng OnDisable, OnDestroy, OnApplicationQuit với identity cache và trạng thái fighter.

Unity không cung cấp requester/signal sender qua callback quitting. Callback cũng có thể không chạy khi crash/forced kill.
Tham khảo [Application.quitting](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/Application-quitting.html)
và [Application.wantsToQuit](https://docs.unity3d.com/6000.4/Documentation/ScriptReference/Application-wantsToQuit.html).

Chạy dưới đúng user/display như launcher hiện tại:

```bash
bash ./observe-renderer.sh
```

Wrapper gọi launcher cũ, ghi child PID, exit status, signal gửi tới wrapper rồi chuyển tới child.
File `logs/renderer-exit-<UTC>-<PID>.log` không in args/credential.
Wrapper không thêm timeout/-quit, không tự restart.
Nếu supervisor dừng cả process group, hoặc chỉ gửi signal thẳng cho player,
wrapper có thể không thấy sender.
Exit status 139/143/137 thường tương ứng 128+SIGSEGV/SIGTERM/SIGKILL,
nhưng chương trình cũng có thể tự exit cùng số đó.
Không kết luận OOM chỉ từ 137. Đối chiếu strace và host/container logs.

Nếu cần biết signal sender:

```bash
BOM_RENDERER_DISABLE_IME=1 bash ./debug-linux-startup.sh . trace
```

Dừng renderer cũ trước để tránh hai instance. `termination-context.txt` trích signal TERM/INT/HUP/QUIT và exit_group.
Trace gốc giữ si_code/si_pid/si_uid khi kernel cung cấp; PID có thể thuộc namespace container.
Không thấy signal không chứng minh có lời gọi Application.Quit; X11 window close là một đường khác cần đối chiếu.

## Contract publisher-token đã đối chiếu

Source Unity và §5.2 của tài liệu UNITY_INTEGRATION.md người dùng cung cấp khớp nhau:

```http
POST https://bom.0space.ai/api/livekit/publisher-token
Authorization: Bearer <renderer credential supplied at runtime>
Content-Type: application/json

{"room_name":"bom-arena-live","participant_identity":"unity-bom-arena-live"}
```

Trong renderer mode, token lấy từ BOM_RENDERER_TOKEN / RENDERER_TOKEN / rendererToken trong local config;
LiveKitPublisher.Start gọi SetTokenEndpointAuthorization với Bearer credential đó.
Đây là credential renderer của BE, không phải LiveKit API secret hoặc JWT participant.

| Phép thử được báo | Điều đã biết |
|---|---|
| GET / HTTP 200 | Website trả lời; không chứng minh dịch vụ cấp JWT đã sẵn sàng |
| GET publisher-token HTTP 405 | Route không chấp nhận GET theo phép thử này |
| POST {} thiếu Authorization HTTP 401 | Request không xác thực bị từ chối |
| Unity POST có auth, đúng room/identity HTTP 503 | Request không được cấp token; chưa tới bước tạo room/video |

Theo tài liệu BE, 401 là UNAUTHENTICATED, 503 là STREAM_UNAVAILABLE (LiveKit chưa bật).
Việc request có credential nhận 503 phù hợp với nhánh kiểm tra LiveKit sau authentication,
nhưng thứ tự middleware/guard thực tế chỉ xác nhận được khi đọc route và log BE đang deploy.
Thiếu LIVEKIT_API_KEY/LIVEKIT_API_SECRET, URL, feature flag hoặc lỗi signer/provider đều chưa được xác nhận.
Không tự điền secret hoặc đổi credential Unity chỉ dựa vào mã HTTP.

Để thử đúng request một lần từ Vast.ai mà không in JWT:

```bash
set -a
source ./renderer.env
set +a
python3 ./probe-publisher-token.py
```

Nếu dùng BomRenderer.local.json thì chỉ cần lệnh python3. Probe đọc config cạnh script hoặc BOM_RENDERER_CONFIG.
Kết quả chỉ có UTC, HTTP, errorCode, request/correlation ID nếu có và hai cờ cho response 200.
Probe không connect LiveKit room, không publish và không ảnh hưởng instance Unity đang phát.

## Việc cần làm ở BE sau khi có source/log

1. Đọc `app/api/livekit/publisher-token/route.ts` và `server/live/livekit.ts` đúng commit đang deploy.
2. Xác định guard trả STREAM_UNAVAILABLE, tên env và feature flag thực tế; kiểm tra presence, không in giá trị secret.
3. Đối chiếu request ID/UTC của probe với access/error log trong khoảng 11:20–11:25 UTC ngày 2026-11-12 cho log cũ.
4. Nếu guard báo thiếu cấu hình: cấp giá trị LiveKit thật trên BE, restart/reload đúng service/container nhận env.
   Nếu signer/provider ném lỗi: sửa theo exception thực tế, giữ nguyên contract token và battle/socket.
5. Log BE chỉ gồm stage, HTTP, error code, request ID và exception đã che secret; không log Authorization/JWT/env values.
6. Chỉ nghiệm thu token khi POST xác thực trả 200 với server_url và participant_token thật.

Chưa sửa code/config BE vì chưa có source hoặc quyền máy chủ. Chưa xác định nguyên nhân Player thoát.
Không có thay đổi mới vào battle, Socket.IO hoặc thuật toán connect/publish LiveKit
trong lần rà soát shutdown này.

## Kiểm tra trên máy phát triển

- Compile C# runtime Editor, standalone Linux Player và Editor scripts: thành công.
- Unity Editor đã import và compile các file lifecycle mới.
- Chạy lại validation trong Unity Editor: PASS 244 checks / 18 case pose/animation,
  gồm reset wrapper CharacterCombat đã destroy và giữ nguyên completion/pose cho object còn sống.
- Bash syntax check cho observer và startup debugger: thành công.
- Observer qua 4 fixture: exit 0, exit 17, child SIGTERM (143), forward TERM tới child thoát 0.
- Token probe qua 6 fixture HTTP/local: 200, 401, 503, redirect 302 bị chặn, JWT trong error field bị che,
  và thiếu credential thì không gửi request. Kiểm tra request có đúng Bearer/header/body, không in JWT/credential.
- Fixture dùng HTTP server local và credential giả; không join room hoặc tác động BE/trận đấu thật.
- Chưa chạy bản build mới trên Vast.ai, chưa xác định signal/requester và chưa kiểm tra được log BE.
