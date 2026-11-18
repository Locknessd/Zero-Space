# LiveKit và lỗi teardown trên Linux — 2026-11-12

Cập nhật khi có log Physics/Input shutdown và HTTP 401/503:
xem [điều tra shutdown và token](BOM_SHUTDOWN_TOKEN_REVIEW.md), gồm audit Quit/scene và cách lấy exit status/signal.

## Các kết luận đã có bằng chứng

Người dùng xác nhận workaround IME giúp player vượt SIGSEGV: OpenGL 4.5 khởi tạo,
Socket.IO Connected, subscribe current và snapshot renderer YOU thành công.
Snapshot ENDED/turn 10 là checkpoint trận đã kết thúc; không phải lỗi socket và không chặn publisher.

Stack đầy đủ của NullReferenceException:

```text
UnityEngine.Component.get_gameObject
UnityEngine.Component.GetComponentsInChildren<T>
CharacterCombat.ResetCombat
CharacterCombat.ResetCombatKeepingServerDownPose
GameManager.StopBomAction
GameManager.OnDisable
```

Lệnh gây lỗi trong source là `GetComponentsInChildren<TrumpWeaponManager>(true)` ở ResetCombat.
Component receiver đã không còn native object hợp lệ; wrapper C# vẫn tồn tại nên `?.` không chặn lời gọi.
Không phải null ở RenderTexture/Room/LocalVideoTrack trong stack này.
Chưa biết từ trace cũ actor bên trái hay bên phải bị hủy trước; log lifecycle mới ghi leftAlive/rightAlive.

Publisher Disconnected được log trước exception. Stack không chứa lời gọi LiveKit.
Chưa có bằng chứng exception reset combat là nguyên nhân trực tiếp khiến room ngắt.
Cả hai có thể cùng xuất hiện lúc scene/GameObject/process bị tắt; nguyên nhân tắt phải đối chiếu lifecycle log
và lệnh chạy thực tế, gồm timeout/-quit/supervisor. Không tự sửa flow scene hay ép DontDestroyOnLoad.

Phép thử riêng từ máy phát triển, POST đúng publisher-token endpoint bằng credential runtime, nhận:

```text
HTTP 503
error.code = STREAM_UNAVAILABLE
```

Đây là kết quả endpoint ở thời điểm kiểm tra, không thay thế HTTP status của request trên VPS.
Nó xác nhận đường cấp token hiện chưa sẵn sàng từ phép thử đó; không suy đoán gói cấu hình BE nào thiếu.
BE/vận hành cần kiểm tra provider LiveKit và log endpoint. Unity không thể tạo publisher JWT thay BE.

## Bản sửa tối thiểu

- StopBomAction dùng `if (leftCombat)` / `if (rightCombat)` trước khi reset.
- ResetCombat và ResetCombatKeepingServerDownPose trả về ngay nếu `!this`.
- Các reference Unity khác trong cùng teardown (weapon VFX/camera/coroutine owner) được kiểm tra bằng Unity bool.
- Giữ nguyên đường reset, giữ pose KO và kết quả sequence cho object còn sống.
- Không thay đổi tính HP, chọn animation, tín hiệu V4, Socket.IO hay cơ chế Loading → Battle.

## Luồng publisher thực tế

1. Start đọc runtime config; chờ Socket.IO renderer YOU.
2. Connecting là bắt đầu một attempt, trước khi có token.
3. POST `https://bom.0space.ai/api/livekit/publisher-token` với Bearer renderer credential.
   Body: room_name=bom-arena-live, participant_identity=unity-bom-arena-live.
4. Cần HTTP 200 JSON có participant_token (hoặc token) và server_url thật.
5. Kiểm tra URL/JWT roomJoin, room, canPublish/camera source và expiry.
   Kiểm tra local không xác minh chữ ký; LiveKit server vẫn là nơi xác minh quyền thật.
6. Tạo SDK Room, gọi Connect với AutoSubscribe/Dynacast/AdaptiveStream=false, JoinRetries=0.
7. Chỉ sau Connect thành công, có LocalParticipant và room đúng tên mới ghi Connected.
8. Tạo RenderTexture output 1280×960 và FrameTextureSource kế thừa TextureVideoSource có thật trong SDK.
   Tạo LocalVideoTrack battle-camera, PublishTrack với SourceCamera, VP8/H264, 2000 kbps, tối đa 60 FPS.
9. Chỉ khi instruction không lỗi và publication đã đăng ký mới Start source/coroutine capture, ghi Publishing.
10. Camera có targetTexture thì đọc texture đó; nếu không, chụp Game View cuối frame để có cả HUD.
    Không thay đổi camera follow/targetTexture đang dùng bởi game.

Với HTTP 503, attempt chưa tới Room.Create hay video allocation.
Theo log cũ chưa có Connected/Publishing, chưa có bằng chứng video pipeline đã chạy trên VPS.

## Log mới để phân biệt các nguyên nhân

Mỗi log chẩn đoán có owner instance ID, attempt và step; không in JWT/Authorization/response body.
Endpoint log bỏ user info, query và fragment. Exception.ToString giữ stack trace sau khi che credential.

| Step | Ý nghĩa |
|---|---|
| Startup | Object/scene, batchMode, có cờ -quit, GPU/API và AsyncGPUReadback |
| Attempt | Room, token endpoint và có authorization hay chưa |
| Token.Request / Token.Response | POST và HTTP/result/transport |
| Token.Validated | Token vượt kiểm tra local; chưa phải join room thành công |
| Room.Create / Room.Connect | Đã đi vào SDK room |
| Room.ConnectResult | IsError, ConnectionState, có LocalParticipant |
| Video.Allocate / Video.Source / Video.TrackCreate | Camera, kích thước/format/RT và tạo track |
| Track.Publish / Track.PublishResult | Codec/bitrate, IsError và track SID |
| Capture.Start / FirstCopy | Bắt đầu capture, đã copy được frame |
| Capture.FirstNativeFrame | GPU readback đã có dữ liệu và gửi FFI; chưa chứng minh viewer decode |
| Room.State / Room.Disconnected | Trạng thái SDK và disconnect reason |
| Lifecycle / Canceled | OnDisable, OnDestroy, OnApplicationQuit hoặc cancellation |
| Cleanup.* / TaskFault | Bước dọn tài nguyên hoặc lỗi task ngoài catch chính |

Ví dụ nếu lỗi do token endpoint:

```text
step=Token.Response ... HTTP=503 ...
Backend token request failed (HTTP 503, code=STREAM_UNAVAILABLE)
Disconnected
Reconnecting
```

Nếu publisher bị disable trong lúc đợi token, sẽ có Lifecycle OnDisable/Disconnect và Canceled,
không được coi là LiveKit server đã nhận rồi đá publisher ra.
`[BOM lifecycle]` ghi GameManager OnDisable/OnApplicationQuit cùng trạng thái tồn tại của hai actor.

## Build và lấy số dòng C#

Stack hiện tại đã đủ khoanh vùng lỗi cleanup, không bắt buộc Development Build để biết nguyên nhân này.
Để có số dòng source và log mới, dùng:

`Tools → Streaming → BOM → Build Linux Diagnostic Renderer`

Menu dùng Development + AllowDebugging (Script Debugging), Player subtarget và vẫn scrub credential trong bản scene build.
Không bật Wait For Managed Debugger khi chạy không có IDE attach. Không dùng -nographics.
Publisher bật Full exception stack lúc chạy nếu Full Exception Stacks=true; không sửa asset ProjectSettings.
Log ở logs/Player.log hoặc đường -logFile đã cấu hình. File PDB/symbol phải khớp đúng bản build upload.

## Kiểm tra

- Compile runtime Editor/Linux Player và Editor scripts với references Unity thật: thành công, không có lỗi C#.
- Chạy validation trong Unity 6000.4.0f1 Editor: PASS, 244 checks / 18 case animation và pose.
- Native regression dùng wrapper CharacterCombat sau DestroyImmediate: reset/giữ pose trả về an toàn.
- Các case pose KO, HP=0 bỏ GetUp, hồi sinh và completion hiện có vẫn được chạy để kiểm tra đường object còn sống.
- Kiểm tra redaction giữ stack frame nhưng loại renderer credential, Bearer token, JWT và URL query/user info.
- Chưa xác minh join/publish video production trên VPS; endpoint 503 là blocker độc lập.
