# Phát trận đấu Unity lên LiveKit

> Production BOM Arena từ 2026-11-09 dùng **một room cố định `bom-arena-live` cho mọi trận**,
> cùng Socket.IO V4 và Token Endpoint BE mới. Xem [BOM_RENDERER_INTEGRATION.md](BOM_RENDERER_INTEGRATION.md).
> Các ví dụ một-room-mỗi-trận bên dưới là hướng dẫn generic, không dùng cho BOM mode.

## Trạng thái project và phạm vi thay đổi

- Unity: **6000.4.0f1**, URP **17.5.0**.
- SDK có sẵn: `Assets/client-sdk-unity-main`, `package.json` ghi **2.1.1**.
- Native FFI được SDK ghim tại `version.ini`: **livekit-ffi@v0.13.2**.
- Scene đang mở: `Assets/Scenes/BattleScene.unity`.
- Luồng chạy cấu hình trong `LoadingScene`: `LoaddingManager.targetSceneName = BattleScene`.
- Main Camera: Camera component fileID `330585545`, full viewport, display 0, không có targetTexture.
- Player Settings hiện có kích thước mặc định **1024×768**, `runInBackground = true`.
- Không sửa GameManager, WebSocketManager, animation, combat, camera controller hoặc scene có sẵn.
- Chỉ phát video. Chưa cấu hình/publish audio; âm thanh game hiện tại vẫn hoạt động như trước.

Publisher độc lập với Backend WebSocket. Việc join/subscribe của người xem không gọi bất kỳ hàm
khởi tạo, reset, replay hoặc nhận event trận đấu nào trong Unity.

## Gắn vào scene và chạy

1. Đợi Unity import/compile các script mới. Nếu cần, chọn **Assets → Refresh**.
2. Mở `Assets/Scenes/BattleScene.unity` để cấu hình publisher một lần.
   Đây là scene mà `LoadingScene` hiện đang chuyển tới, theo `LoaddingManager.targetSceneName`.
3. Chọn **Tools → Streaming → Add LiveKit Publisher to Active Scene**.
   Menu tạo GameObject `LiveKitPublisher`, gắn component và tham chiếu `Camera.main`.
   Chạy menu lần nữa sẽ chọn object hiện có trong scene, không thêm bản trùng.
4. Kiểm tra `Stream Camera` là Main Camera của scene đó, rồi lưu scene bằng Ctrl+S.
5. Điền `Server Url`, `Room Name` và `Access Token`; hoặc điền `Room Name` và `Token Endpoint`.
   Thông tin kết nối được để **trống** trong source, cần cung cấp URL/token thực tế của bạn.
6. Bật `Auto Connect`, lưu scene trận đấu, rồi mở lại `Assets/Scenes/LoadingScene.unity` để nhấn Play.
   Khi luồng Backend hiện có kích hoạt `BattleScene`, publisher trong scene đó tự Start và kết nối.
   Giữ **Game View** đang hiển thị để capture video.
7. Dùng Build Profiles để chọn **Windows x86_64** hoặc **Linux x86_64** khi build publisher.
   Editor hiện đang chọn target Web; tích hợp này không tự thay đổi build target của project.

Cũng có thể tạo Empty GameObject và Add Component → Streaming → LiveKit Publisher thủ công.
Không cần gắn component vào camera hoặc thay đổi camera theo dõi nhân vật.
Không cần gắn publisher vào `LoadingScene`. Publisher đặt ở scene trận đấu vẫn tự chạy khi scene đó được load.
Nếu đổi `LoaddingManager.targetSceneName` sang `BattleStreetScene`/`BattleImageScene`, thêm publisher vào scene đích tương ứng.
Publisher đóng khi scene bị hủy; không tự gọi DontDestroyOnLoad và không giữ tham chiếu camera scene cũ.

## Inspector

| Trường | Mặc định / ý nghĩa |
| --- | --- |
| Server Url | Trống; URL WS(S) thật của LiveKit; production dùng WSS |
| Room Name | Trống; một tên riêng cho mỗi trận, phải trùng `video.room` trong JWT |
| Access Token | Trống; JWT publisher dùng để thử trong Editor |
| Token Endpoint | Trống; endpoint Backend trả JWT mới mỗi lần join lại |
| Publisher Identity | Trống → `unity-` + Room Name; Backend phải xác thực quyền sử dụng identity này |
| Read Environment Variables | Bật; biến môi trường được áp dụng ở Start, trước Auto Connect |
| Stream Camera | Camera.main nếu chưa gán |
| Video Resolution | **1280×960**, cùng tỷ lệ 4:3 với Player Settings hiện tại |
| Frames Per Second | **60**; giới hạn tốc độ lấy hình và `VideoEncoding.MaxFramerate` |
| Bitrate Kbps | **2000**; `VideoEncoding.MaxBitrate = 2_000_000` bit/s |
| Codec | **VP8**; có thể chọn H264 nếu native encoder/server/browser hỗ trợ |
| Flip Video Vertically | Bật; bù bước lật Y của SDK cho Game View capture hiện tại trên Windows/DX11 |
| Auto Connect / Auto Reconnect | Bật |
| Operation Timeout Seconds | 30; giới hạn chờ token/Connect/PublishTrack |
| SDK Reconnect Timeout Seconds | 30; cho SDK thời gian phục hồi phiên hiện có |
| Initial / Max Reconnect Delay | 1 / 30 giây; 1, 2, 4, 8, 16, 30, 30… |
| Max Reconnect Attempts | 10 lần liên tiếp; 0 để thử vô hạn với delay có giới hạn |

Có thể đổi resolution sang **1280×720**. Khi tỷ lệ đầu vào khác đầu ra, video có viền đen,
không kéo giãn hoặc thay đổi góc nhìn của camera. Cấu hình video được áp dụng khi tạo phiên mới;
sau khi chỉnh Inspector lúc đang chạy, Disconnect rồi Connect để áp dụng đồng bộ.

`MaxBitrate` là trần cho encoder, không phải bitrate cố định được đảm bảo. WebRTC có thể giảm bitrate
theo băng thông. 60 FPS là tốc độ mục tiêu tối đa; GPU/render/readback phải đủ nhanh mới đạt được.
Publisher không thay đổi `Time.timeScale`, vSync hoặc `Application.targetFrameRate` của game.
Nếu game đang bị giới hạn 30 FPS thì stream cũng không thể có 60 khung hình mới mỗi giây.

SDK này không cung cấp một tham số public chung để đặt độ trễ encoder theo mili giây.
Triển khai không thêm hàng đợi khung hình; readback bận thì bỏ qua yêu cầu lấy hình mới.
Tắt simulcast và dynacast để duy trì một lớp video chung, kể cả khi chưa có người xem.
Không tự fallback codec bằng cách publish thêm track; đổi codec rồi kết nối lại nếu encoder báo lỗi.

## Cách lấy hình và API SDK thật

Các API được đối chiếu trực tiếp với mã nguồn SDK đã import:

- `Room.Connect(string url, string token, LiveKit.RoomOptions options)` → `ConnectInstruction`.
- `TextureVideoSource(Texture texture)` và các phương thức protected `ReadBuffer()` / `SendFrame()`.
- `LocalVideoTrack.CreateVideoTrack(string name, RtcVideoSource source, Room room)`.
- `room.LocalParticipant.PublishTrack(track, TrackPublishOptions)` → `PublishTrackInstruction`.
- `TrackPublishOptions.VideoEncoding`, `VideoCodec`, `Simulcast`, `Source`.
- `ConnectionStateChanged`, `DisconnectedWithReason`.
- `Room.Dispose()`, `RtcVideoSource.Dispose()`, public FFI SafeHandle của track.

Không dùng `CameraVideoSource` vì implementation hiện có tự ghi `Camera.targetTexture` và chụp màn hình.
Với Main Camera hiện tại, publisher chụp **Game View hoàn chỉnh sau khi render**, gồm camera và overlay HUD,
rồi đưa RenderTexture cố định vào `TextureVideoSource`.
Do đó, display 0 có camera/UI khác thì phần đó cũng có trong video. Đây không phải capture riêng từng layer.
Chỉ hỗ trợ Main Camera full viewport trên display 0 khi camera không có targetTexture.

Nếu camera được gán đã có `targetTexture`, publisher đọc texture đó trực tiếp mà không gán/thay thế nó.
Overlay UI ngoài texture sẽ không nằm trong chế độ capture này.

Một lớp con nhỏ gọi các phương thức protected thật của SDK theo thứ tự gửi readback đã xong,
rồi yêu cầu readback tiếp theo. Không chạy thêm `source.Update()` song song.
Thứ tự này tránh việc vòng Update mặc định phải dùng hai tick cho một lần read/send.
Khi dừng, hoàn tất GPU readback trước khi SDK giải phóng NativeArray.
Publisher bù chiều dọc khi copy vào output texture, trước bước lật Y có sẵn trong SDK.
Tham số `Flip Video Vertically` có thể chỉnh ngay trong Inspector nếu graphics backend khác cho hướng ảnh khác.
Chỉ đổi tọa độ lấy mẫu theo chiều dọc; bố cục trái/phải và camera của game được giữ nguyên.
Kiểm tra GPU offline: **Tools → Streaming → Validate Video Orientation (Offline GPU)**.
Kiểm tra dùng ảnh mẫu bốn góc khác màu và đọc byte thật của nguồn SDK trước khi encode.

## Token Backend và Room Name

Room được LiveKit xác định từ **JWT grant**, không phải tham số riêng của `Room.Connect`.
Script kiểm tra grant phòng trước khi join và kiểm tra `room.Name` thực tế sau khi Connect thành công.
Đọc claim phía client chỉ giúp phát hiện cấu hình sai; LiveKit Server mới xác minh chữ ký token.

Token Endpoint được ưu tiên hơn Access Token nếu đã điền. Mỗi lần join lại đều gọi endpoint để lấy token mới.

Request:

```http
POST <TOKEN_ENDPOINT_THỰC_TẾ>
Content-Type: application/json
Authorization: Bearer <QUYỀN_GỌI_BACKEND_NẾU_CẦN>
```

```json
{
  "room_name": "<ROOM_CỦA_TRẬN_ĐẤU>",
  "participant_identity": "<IDENTITY_PUBLISHER>"
}
```

Response HTTP 200 hoặc 201:

```json
{
  "participant_token": "<JWT_PUBLISHER_DO_BACKEND_KÝ>",
  "server_url": "<WSS_URL_THỰC_TẾ>"
}
```

`token` được chấp nhận như alias của `participant_token` cho Backend hiện có.
`server_url` chỉ được dùng nếu Server Url trong Inspector đang trống.
Endpoint mẫu này là **hợp đồng cần triển khai ở Backend**, chưa tạo endpoint trên VPS của bạn.
Backend giữ LiveKit API key/secret, xác thực caller và kiểm tra quyền publish đúng trận đấu,
không cấp quyền chỉ dựa vào `room_name`/identity do client gửi.

JWT publisher nên có grant:

```json
{
  "roomJoin": true,
  "room": "<ROOM_CỦA_TRẬN_ĐẤU>",
  "canPublish": true,
  "canPublishSources": ["camera"],
  "canSubscribe": false,
  "canPublishData": false
}
```

JWT người xem: cùng room, identity riêng cho mỗi người, `roomJoin: true`, `canSubscribe: true`,
`canPublish: false`, `canPublishData: false`. Không cấp API secret hoặc token publisher cho frontend.

## Cấu hình runtime

Gọi các phương thức sau trên Unity main thread, trước khi Connect:

```csharp
publisher.Configure(actualServerUrl, battleRoomName, backendTokenEndpoint: actualBackendEndpoint);
publisher.SetTokenEndpointAuthorization("Bearer " + shortLivedBackendCredential);
publisher.Connect();
```

Có thể truyền JWT thử nghiệm bằng đối số `token` của Configure thay cho endpoint.
Nếu đổi room khi đang chạy: `await publisher.DisconnectAsync()`, rồi Configure/Connect.
Configure sẽ báo lỗi nếu còn operation/phiên đang chạy, tránh đổi cấu hình giữa lúc join/publish.
`IsConnected`, `IsPublishing`, `State`, `LastError`, `StateChanged` dùng cho monitor vận hành.

Các biến môi trường tùy chọn, giá trị thực tế được cung cấp bên ngoài source:

```text
LIVEKIT_URL
LIVEKIT_ROOM
LIVEKIT_TOKEN
LIVEKIT_TOKEN_ENDPOINT
LIVEKIT_PUBLISHER_IDENTITY
LIVEKIT_TOKEN_AUTHORIZATION
```

`LIVEKIT_TOKEN_AUTHORIZATION` là nguyên giá trị HTTP Authorization header, chẳng hạn bearer credential
ngắn hạn để gọi Backend; không phải LiveKit API secret. Không serialize header này vào scene.

## Reconnect và vòng đời

1. Chỉ một connection task và một publisher sở hữu phiên trong mỗi Unity process.
2. Chỉ tạo một track tên `battle-camera` sau khi Connect thật sự thành công.
3. Chỉ log `Publishing` khi PublishTrack hoàn tất, không lỗi và publication đã có SID trong participant.
4. Khi SDK báo Reconnecting, giữ nguyên track/source và cho SDK phục hồi; không gọi PublishTrack lần nữa.
5. Nếu SDK báo Disconnected hoặc phục hồi quá timeout, đóng room cũ, dừng capture, giải phóng source/track.
6. Thử lại với exponential backoff có giới hạn; fetch token mới nếu dùng endpoint.
7. Sau khi phát ổn định ít nhất 10 giây, bộ đếm lỗi liên tiếp được reset.
8. Disconnect, OnDisable, OnDestroy, OnApplicationQuit đều dừng capture và cleanup idempotent.

Giới hạn SDK cần biết: `Room.Disconnect()` không hủy được một `ConnectInstruction` còn pending.
Nếu timeout hoặc dừng đúng lúc native Connect đang chạy, script chờ callback đó xong rồi đóng room,
trước khi cho phiên kế tiếp join. Vì thế thời gian chờ native có thể dài hơn Operation Timeout.
Không tạo thêm phiên song song để tránh một kết nối cũ thành công muộn đá publisher mới cùng identity.
Nếu native SDK hoàn toàn không trả callback, cần restart process; script không thể hủy operation bằng API không tồn tại.

`PublishTrackInstruction` trong snapshot SDK này chỉ có `IsError`, không expose chuỗi Error.
Publisher kiểm tra cả IsError và publication/SID; thông tin lỗi native chi tiết cần xem log SDK/LiveKit Server.
Đã vá tối thiểu `Runtime/Scripts/Core/Participant.cs` của SDK: callback lỗi có thể không có Publication,
nên phải trả IsError và hoàn tất an toàn; callback thành công chỉ đánh dấu IsDone sau khi đăng ký publication.
Không thêm hoặc đổi chữ ký API. Giữ lại bản vá này nếu thay thế/nâng cấp SDK mà upstream chưa sửa tương đương.

## Frontend: cùng một luồng live cho mọi người

Backend chỉ khởi chạy **một Unity process cho một trận đấu/room**. Việc mở website chỉ lấy token subscriber
và kết nối vào room đã có publisher; không gọi endpoint tạo lại Unity hoặc replay event trận đấu.
Frontend đăng ký listener trước khi connect, rồi subscribe track đang phát, bao gồm người vào muộn.

Ví dụ tích hợp vào frontend đang có, dùng `livekit-client`:

```javascript
import { Room, RoomEvent, Track } from 'livekit-client';

const room = new Room();
room.on(RoomEvent.TrackSubscribed, (track) => {
  if (track.kind !== Track.Kind.Video) return;
  const video = track.attach();
  video.autoplay = true;
  video.muted = true;
  video.playsInline = true;
  document.getElementById('battle-stream').replaceChildren(video);
});
room.on(RoomEvent.TrackUnsubscribed, (track) => {
  track.detach().forEach((element) => element.remove());
});
await room.connect(actualLiveKitUrl, viewerToken, { autoSubscribe: true });
// Khi rời trang/component: await room.disconnect();
```

Các client nhận chung track `battle-camera` từ Unity. Người vào muộn nhận hình trận đấu hiện tại sau khi
WebRTC thiết lập/keyframe đến; hệ thống này không chứa chức năng phát lại từ đầu.
Thời điểm hiển thị giữa các người xem vẫn có thể chênh do mạng và bộ đệm WebRTC từng máy.

## Kiểm tra trên máy và VPS

Khi FE/BE chưa tích hợp LiveKit, có thể tự chạy server và trang xem ngay trên máy Windows:
**Tools → Streaming → Start Local LiveKit Test (Windows)**. Trang mở ở `http://127.0.0.1:8765`,
có URL/room/token thật của server dev local để copy vào publisher và token người xem điền sẵn.
Hướng dẫn từng bước tại `Tools/LiveKitViewer/README.md`. Công cụ này không thay đổi luồng khởi động trận đấu.

Chạy **Tools → Streaming → Validate LiveKit Publisher (Offline)** trong Editor ngoài Play Mode.
Report ghi tại `Temp/LiveKitPublisherValidation.txt`. Kiểm tra token/room, backoff, tham số SDK,
letterbox trên GPU, tạo LocalVideoTrack qua FFI, chặn track trùng và cleanup hai lần.
Đây là kiểm tra offline, không tuyên bố đã join hoặc publish thành công lên VPS.
Kết quả đã chạy trong phiên triển khai và các bước chưa xác minh được ghi tại
`Docs/LIVEKIT_STREAMING_VALIDATION.txt`.

Sau khi có URL/token thực tế:

1. Play: log phải lần lượt có Connecting, Connected và Publishing kèm SID video.
2. Nếu chỉ Connected mà publish thất bại, kiểm tra grant camera/canPublish và codec/native log.
3. Mở frontend A; sau vài giây mở B. Cả hai phải thấy trận đang diễn ra, không reset animation/game.
4. Ngắt mạng publisher rồi nối lại: quan sát Reconnecting hoặc Disconnected → backoff → Connected/Publishing.
   Trong LiveKit chỉ còn một publisher và một video track đang hoạt động sau phục hồi.
5. Thử token hết hạn/room sai: không được log Connected/Publishing thành công cho cấu hình đó.
6. Tắt component/thoát game: participant biến mất, không có capture coroutine hoặc texture còn giữ lại.

Standalone cần thiết bị đồ họa và AsyncGPUReadback. Không dùng Dedicated Server hoặc `-nographics`.
Linux cần môi trường render/display phù hợp và native plugin Linux x86_64 đi kèm SDK.
Máy hiện tại chưa cài module Linux Build Support; cần cài module đó qua Unity Hub để build player Linux.
Trong Editor, chuyển sang Scene tab có thể tạm dừng WaitForEndOfFrame; giữ Game View mở khi thử video.

VPS cần TLS hợp lệ cho WSS và các cổng media đúng theo cấu hình LiveKit. Với cổng mặc định:
TCP 7881 cho ICE/TCP; UDP 50000–60000, hoặc UDP mux 7882 nếu đã cấu hình mux.
WSS hoạt động chưa đảm bảo media UDP đi được; kiểm tra public IP/candidate, firewall và TURN khi cần.

Tài liệu chính thức đối chiếu:

- [LiveKit Unity SDK](https://livekit.github.io/client-sdk-unity/index.html)
- [LiveKit token endpoint](https://docs.livekit.io/frontends/build/authentication/endpoint/)
- [LiveKit tokens và grants](https://docs.livekit.io/home/server/generating-tokens)
- [LiveKit firewall/ports](https://docs.livekit.io/transport/self-hosting/ports-firewall/)
- [Unity CaptureScreenshotIntoRenderTexture](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ScreenCapture.CaptureScreenshotIntoRenderTexture.html)
