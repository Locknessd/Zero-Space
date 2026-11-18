using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using LiveKit;
using LiveKit.Proto;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

public static partial class BomStreamingLocalTest
{
    private static LiveKitPublisher publisher;
    private static Room viewer;
    private static VideoStream videoStream;
    private static RemoteAudioTrack remoteAudio;
    private static RemoteVideoTrack remoteVideo;
    private static Camera testCamera;
    private static long decodedFrames;
    private static readonly BindingFlags Fields = BindingFlags.NonPublic | BindingFlags.Instance;

    private static async void Run()
    {
        var report = new JObject { ["scope"] = "Local Editor isolated server, not VPS or production backend" };
        GameObject root = null;
        AudioClip clip = null;
        try
        {
            if (BomRendererSettings.Enabled || UnityEngine.Object.FindObjectsByType<WebSocketManager>(
                FindObjectsSortMode.None).Length != 0)
                throw new InvalidOperationException("Isolation guard: renderer mode/socket is active.");
            root = new GameObject("Local streaming fixture");
            var cameraObject = new GameObject("Local streaming camera");
            cameraObject.transform.SetParent(root.transform);
            cameraObject.tag = "MainCamera";
            testCamera = cameraObject.AddComponent<Camera>();
            testCamera.clearFlags = CameraClearFlags.SolidColor;
            cameraObject.AddComponent<AudioListener>();
            var tone = root.AddComponent<AudioSource>();
            clip = AudioClip.Create("Local audio test tone", 48000, 1, 48000, false);
            var samples = new float[48000];
            for (int i = 0; i < samples.Length; i++) samples[i] = .1f * Mathf.Sin(i * 2 * Mathf.PI * 440 / 48000);
            clip.SetData(samples, 0);
            tone.clip = clip;
            tone.loop = true;
            tone.volume = .1f;
            tone.Play();
            publisher = root.AddComponent<LiveKitPublisher>();
            Set("autoConnect", false);
            Set("readEnvironmentVariables", false);
            Set("streamCamera", testCamera);
            Set("manageRenderFrameRate", false);
            Set("publishGameAudio", true);
            // This development machine has no NVIDIA encoder; the fixture explicitly tests software transport.
            Set("streamingPreset", LiveKitPublisher.StreamingPreset.HD720p60);
            Set("codec", LiveKitPublisher.PublisherCodec.VP8);
            Set("encoderBackend", VideoEncoderBackend.EncoderBackendSoftware);
            Set("performanceLogInterval", 2f);
            string room = SessionState.GetString(Prefix + "room", "");
            publisher.Configure(Url, room, Token(room, "local-publisher", true));
            await Task.Yield();
            await Task.Yield();
            publisher.Connect();
            viewer = new Room();
            decodedFrames = 0;
            viewer.TrackSubscribed += Subscribed;
            viewer.TrackUnsubscribed += Unsubscribed;
            var connection = viewer.Connect(Url, Token(room, "local-viewer", false), new LiveKit.RoomOptions());
            await Wait(() => connection.IsDone, "viewer connection");
            if (connection.IsError) throw new InvalidOperationException("Local viewer connection failed.");
            var passes = new JArray();
            for (int pass = 0; pass < 2; pass++)
            {
                long before = Interlocked.Read(ref decodedFrames);
                await Wait(() => publisher.IsPublishing && Get<bool>("_audioPublished") &&
                    remoteAudio != null && Interlocked.Read(ref decodedFrames) - before >= 30,
                    "real audio/video publication and decoded frames");
                await Wait(() => Get<long>("_audioPackets") >= 100, "listener PCM packets");
                var buffer = Get<GameAudioBuffer>("_audioBuffer");
                if (buffer.Peak <= .0001f) throw new InvalidOperationException("Listener did not capture the test tone.");
                var statistics = ((ITrack)remoteAudio).GetStats();
                await Wait(() => statistics.IsDone, "remote audio stats");
                ulong packets = statistics.Stats?.Where(entry => entry.InboundRtp?.Stream?.Kind == "audio")
                    .Aggregate(0UL, (sum, entry) => sum + (entry.InboundRtp.Received?.PacketsReceived ?? 0)) ?? 0;
                if (packets == 0) throw new InvalidOperationException("No received audio RTP packets.");
                var videoStatistics = ((ITrack)remoteVideo).GetStats();
                await Wait(() => videoStatistics.IsDone, "remote video stats");
                var inbound = videoStatistics.Stats?.Select(entry => entry.InboundRtp)
                    .FirstOrDefault(entry => entry?.Stream?.Kind == "video")?.Inbound;
                if (inbound == null || inbound.FrameWidth != 1280 || inbound.FrameHeight != 720)
                    throw new InvalidOperationException("Subscriber did not decode the requested 1280x720 video.");
                var localVideo = Get<LocalVideoTrack>("_videoTrack");
                var localAudio = Get<LocalAudioTrack>("_audioTrack");
                int publications = viewer.RemoteParticipants.Values.Sum(participant => participant.Tracks.Count);
                if (publications != 2) throw new InvalidOperationException("Expected one video and one audio publication.");
                passes.Add(new JObject
                {
                    ["pass"] = pass, ["decodedVideoFrames"] = Interlocked.Read(ref decodedFrames) - before,
                    ["receivedAudioPackets"] = packets, ["audioPeak"] = buffer.Peak,
                    ["publicationCount"] = publications, ["videoSid"] = localVideo.Sid, ["audioSid"] = localAudio.Sid
                });
                ((JObject)passes[passes.Count - 1])["decodedWidth"] = inbound.FrameWidth;
                ((JObject)passes[passes.Count - 1])["decodedHeight"] = inbound.FrameHeight;
                if (pass == 0)
                {
                    // Close the SDK room without canceling publisher intent: its own retry loop must recover.
                    Get<Room>("_room").Disconnect();
                    await Wait(() => localVideo.Handle.IsClosed && localAudio.Handle.IsClosed,
                        "automatic recovery released old track handles");
                    report["automatic_full_rejoin"] = true;
                }
                else await publisher.DisconnectAsync();
                if (!localVideo.Handle.IsClosed || !localAudio.Handle.IsClosed)
                    throw new InvalidOperationException("Track handles were not closed after disconnect.");
                await Wait(() => viewer.RemoteParticipants.Values.All(participant => participant.Tracks.Count == 0),
                    "old publications removed");
            }
            report["passes"] = passes;
            report["status"] = "PASS";
            report["limitations"] = "SDK room closed then automatic rejoin; local audio RTP/decoded video. " +
                "Not a real network outage, production token endpoint, VPS/NVENC or browser sync test.";
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.GetType().Name + ": " + exception.Message;
        }
        finally
        {
            if (publisher)
            {
                try { await publisher.DisconnectAsync(); }
                catch (Exception) { }
            }
            videoStream?.Dispose();
            videoStream = null;
            viewer?.Dispose();
            viewer = null;
            remoteAudio = null;
            remoteVideo = null;
            if (root) UnityEngine.Object.Destroy(root);
            if (clip) UnityEngine.Object.Destroy(clip);
            report["utc"] = DateTime.UtcNow.ToString("O");
            Directory.CreateDirectory(DirectoryPath);
            File.WriteAllText(DirectoryPath + "/result.json", report.ToString());
            Debug.Log("[BOM Local AV] " + report);
            EditorApplication.delayCall += () => EditorApplication.isPlaying = false;
        }
    }

    private static async Task Wait(Func<bool> condition, string stage)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + 45;
        while (!condition())
        {
            if (Time.realtimeSinceStartupAsDouble > deadline) throw new TimeoutException(stage);
            if (!Application.isPlaying) throw new OperationCanceledException("Local test stopped.");
            if (testCamera) testCamera.backgroundColor = new Color(Mathf.PingPong(Time.unscaledTime, 1), .2f, .4f);
            await Task.Yield();
        }
    }

    private static void Subscribed(IRemoteTrack track, RemoteTrackPublication publication, RemoteParticipant participant)
    {
        if (track is RemoteVideoTrack video)
        {
            remoteVideo = video;
            videoStream?.Dispose();
            videoStream = new VideoStream(video);
            videoStream.FrameReceived += _ => Interlocked.Increment(ref decodedFrames);
            videoStream.Start();
        }
        else if (track is RemoteAudioTrack audio) remoteAudio = audio;
    }

    private static void Unsubscribed(IRemoteTrack track, RemoteTrackPublication publication, RemoteParticipant participant)
    {
        if (track is RemoteVideoTrack) { videoStream?.Dispose(); videoStream = null; remoteVideo = null; }
        if (track is RemoteAudioTrack) remoteAudio = null;
    }

    private static void Set(string field, object value) => typeof(LiveKitPublisher).GetField(field, Fields)
        .SetValue(publisher, value);
    private static T Get<T>(string field) => (T)typeof(LiveKitPublisher).GetField(field, Fields).GetValue(publisher);
}
