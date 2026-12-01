using System;
using System.IO;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using LiveKit;
using LiveKit.Proto;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using VideoCodec = LiveKit.Proto.VideoCodec;

/// <summary>Offline checks against the imported SDK. Never joins a room or alters the battle scene.</summary>
[InitializeOnLoad]
public static class LiveKitPublisherValidation
{
    private const string RequestPath = "Temp/LiveKitPublisherValidation.request";
    private const string ReportPath = "Temp/LiveKitPublisherValidation.txt";
    private static readonly StringBuilder Report = new StringBuilder();
    private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

    static LiveKitPublisherValidation()
    {
        EditorApplication.update += Poll;
    }

    private static void Poll()
    {
        if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(RequestPath);
        Run();
    }

    [MenuItem("Tools/Streaming/Validate LiveKit Publisher (Offline)")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Report.Clear();
        Report.AppendLine("Offline validation: no server connection or publish acknowledgement is claimed.");
        var preview = EditorSceneManager.NewPreviewScene();
        var gameObject = new GameObject("LiveKit offline validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, preview);
        var camera = gameObject.AddComponent<Camera>();
        var publisher = gameObject.AddComponent<LiveKitPublisher>();
        Set(publisher, "streamCamera", camera);
        Set(publisher, "roomName", "offline-validation");
        try
        {
            CheckTokens(publisher);
            CheckOptionsAndBackoff(publisher);
            CheckPublishErrors();
            CheckLetterbox();
            CheckNativeTrack(publisher, camera);
            Report.AppendLine("PASS: all offline checks completed.");
            Report.AppendLine("NOT TESTED: server join, publish acknowledgement, network loss/recovery, web subscribers.");
        }
        catch (Exception exception)
        {
            Report.AppendLine("FAIL: " + exception);
            Debug.LogException(exception);
        }
        finally
        {
            Call(publisher, "ReleaseSession");
            Object.DestroyImmediate(gameObject);
            EditorSceneManager.ClosePreviewScene(preview);
            Directory.CreateDirectory("Temp");
            File.WriteAllText(ReportPath, Report.ToString());
            Debug.Log("[LiveKitPublisherValidation] " + Report);
        }
    }

    private static void CheckTokens(LiveKitPublisher publisher)
    {
        string valid = Jwt("offline-validation", true, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60);
        Call(publisher, "ValidateTokenRoom", valid);
        Require(true, "Publisher token room/configuration check accepts the requested room");
        ExpectFailure(() => Call(publisher, "ValidateTokenRoom", "invalid"), "Malformed token rejected");
        ExpectFailure(() => Call(publisher, "ValidateTokenRoom", Jwt("different-room", true, long.MaxValue)),
            "Mismatched room rejected");
        ExpectFailure(() => Call(publisher, "ValidateTokenRoom", Jwt("offline-validation", false, long.MaxValue)),
            "Subscriber token rejected");
        ExpectFailure(() => Call(publisher, "ValidateTokenRoom", Jwt("offline-validation", true, 1)),
            "Expired token rejected");
        publisher.Configure("", "");
        var arguments = new object[] { "" };
        bool configured = (bool)Call(publisher, "TryValidateConfiguration", arguments);
        Require(!configured, "Empty connection configuration cannot start a session");
        Set(publisher, "roomName", "offline-validation");
    }

    private static void CheckOptionsAndBackoff(LiveKitPublisher publisher)
    {
        var options = (TrackPublishOptions)Call(publisher, "CreatePublishOptions");
        Require(options.VideoEncoding.MaxBitrate == 6500000 && options.VideoEncoding.MaxFramerate == 60,
            "Installed SDK accepts the production 6.5 Mbps and 60 FPS encoding limits");
        Require((int)Get(publisher, "lowSimulcastHeight") == 480 &&
            (int)Get(publisher, "lowSimulcastBitrateKbps") == 1000 &&
            (int)Get(publisher, "mediumSimulcastBitrateKbps") == 2500,
            "Current Unity default lower layers are 480p/1000 and 720p/2500 on ABI v2");
        Require(options.VideoCodec == VideoCodec.H264 && !options.Simulcast &&
            options.VideoEncoder == VideoEncoderBackend.EncoderBackendSoftware &&
            options.DegradationPreference == DegradationPreference.MaintainFramerateAndResolution &&
            options.Source == TrackSource.SourceCamera, "H264/OpenH264 camera stream; no unverified simulcast ABI");
        Set(publisher, "codec", LiveKitPublisher.PublisherCodec.VP8);
        Require(((TrackPublishOptions)Call(publisher, "CreatePublishOptions")).VideoCodec == VideoCodec.Vp8,
            "Explicit VP8 still maps to the installed SDK enum");
        Set(publisher, "codec", LiveKitPublisher.PublisherCodec.H264);
        Require(((TrackPublishOptions)Call(publisher, "CreatePublishOptions")).VideoCodec == VideoCodec.H264,
            "H264 maps to the actual SDK enum");
        Require((double)Call(publisher, "ReconnectDelay", 1) == 1 &&
            (double)Call(publisher, "ReconnectDelay", 2) == 2 &&
            (double)Call(publisher, "ReconnectDelay", 100) == 15, "Backoff grows and caps at 15s");
    }

    private static void CheckLetterbox()
    {
        var source = new Texture2D(4, 2, TextureFormat.RGBA32, false);
        source.filterMode = FilterMode.Point;
        var pixels = new Color[8];
        for (int index = 0; index < pixels.Length; index++) pixels[index] = Color.red;
        source.SetPixels(pixels);
        source.Apply();
        var output = new RenderTexture(8, 8, 0, RenderTextureFormat.ARGB32);
        var readback = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        var previous = RenderTexture.active;
        output.Create();
        try
        {
            typeof(LiveKitPublisher).GetMethod("CopyWithLetterbox", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { source, output, false });
            RenderTexture.active = output;
            readback.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
            readback.Apply();
            Require(readback.GetPixel(4, 0).r < 0.05f && readback.GetPixel(4, 3).r > 0.8f,
                "GPU output preserves aspect ratio with black bars and visible picture");
        }
        finally
        {
            RenderTexture.active = previous;
            output.Release();
            Object.DestroyImmediate(output);
            Object.DestroyImmediate(readback);
            Object.DestroyImmediate(source);
        }
    }

    private static void CheckPublishErrors()
    {
        foreach (string error in new[] { "offline rejection fixture", "" })
        {
            var instruction = (PublishTrackInstruction)FormatterServices.GetUninitializedObject(
                typeof(PublishTrackInstruction));
            typeof(PublishTrackInstruction).GetField("_asyncId", PrivateInstance).SetValue(instruction, 42UL);
            var callback = new PublishTrackCallback { AsyncId = 42, Error = error };
            typeof(PublishTrackInstruction).GetMethod("OnPublish", PrivateInstance)
                .Invoke(instruction, new object[] { callback });
            Require(instruction.IsDone && instruction.IsError,
                "SDK publish callback with no publication completes as error without NullReference");
        }
    }

    private static void CheckNativeTrack(LiveKitPublisher publisher, Camera camera)
    {
        var originalTarget = camera.targetTexture;
        float originalFov = camera.fieldOfView;
        using var room = new Room();
        Call(publisher, "CreateVideo", room);
        var track = (LocalVideoTrack)Get(publisher, "_videoTrack");
        Require(track != null && !track.Handle.IsInvalid, "Native FFI creates a real LocalVideoTrack offline");
        ExpectFailure(() => Call(publisher, "CreateVideo", room), "Duplicate video creation refused");
        // SDK textures created by ReadBuffer use deferred Destroy and require Play mode.
        // This offline Editor check creates only native source/track handles, with no capture loop.
        Call(publisher, "ReleaseSession");
        Call(publisher, "ReleaseSession");
        Require(Get(publisher, "_videoSource") == null && Get(publisher, "_videoTrack") == null &&
            Get(publisher, "_outputTexture") == null, "Repeated cleanup frees source, track and render target");
        Require(track.Handle.IsClosed, "Track FFI handle released");
        Require(camera.targetTexture == originalTarget && camera.fieldOfView == originalFov,
            "Capture leaves the camera render target and field of view unchanged");
        Require(!publisher.IsConnected && !publisher.IsPublishing, "Offline checks never report live publishing");
    }

    private static string Jwt(string room, bool canPublish, long expiry)
    {
        string claims = "{\"exp\":" + expiry + ",\"video\":{\"room\":\"" + room +
            "\",\"roomJoin\":true,\"canPublish\":" + (canPublish ? "true" : "false") +
            ",\"canPublishSources\":[\"camera\"]}}";
        // Deliberately unsigned fixture. Only local claim validation is tested; no network is contacted.
        return "e30." + Convert.ToBase64String(Encoding.UTF8.GetBytes(claims))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_') + ".offline";
    }

    private static object Call(LiveKitPublisher publisher, string method, params object[] arguments)
    {
        return typeof(LiveKitPublisher).GetMethod(method, PrivateInstance).Invoke(publisher, arguments);
    }

    private static object Get(LiveKitPublisher publisher, string field)
    {
        return typeof(LiveKitPublisher).GetField(field, PrivateInstance).GetValue(publisher);
    }

    private static void Set(LiveKitPublisher publisher, string field, object value)
    {
        typeof(LiveKitPublisher).GetField(field, PrivateInstance).SetValue(publisher, value);
    }

    private static void ExpectFailure(Action action, string description)
    {
        try
        {
            action();
        }
        catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException)
        {
            Require(true, description);
            return;
        }
        throw new InvalidOperationException(description + " did not reject the input.");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Report.AppendLine("PASS: " + description);
    }
}
