using System;
using System.IO;
using System.Reflection;
using System.Text;
using LiveKit;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Check the actual SDK readback bytes before encoding, without changing a game scene.</summary>
[InitializeOnLoad]
public static class LiveKitPublisherOrientationValidation
{
    private const string RequestPath = "Temp/LiveKitPublisherOrientation.request";
    private const string ReportPath = "Temp/LiveKitPublisherOrientation.txt";
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly StringBuilder Report = new StringBuilder();

    static LiveKitPublisherOrientationValidation()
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

    [MenuItem("Tools/Streaming/Validate Video Orientation (Offline GPU)")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        Report.Clear();
        Report.AppendLine("Graphics backend: " + SystemInfo.graphicsDeviceType);
        var scene = EditorSceneManager.NewPreviewScene();
        var gameObject = new GameObject("LiveKit orientation validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        var camera = gameObject.AddComponent<Camera>();
        var publisher = gameObject.AddComponent<LiveKitPublisher>();
        Set(publisher, "streamCamera", camera);
        Set(publisher, "videoResolution", new Vector2Int(8, 8));
        var patternTexture = CreatePattern();
        var pattern = new RenderTexture(8, 8, 0, RenderTextureFormat.ARGB32);
        pattern.Create();
        // Exercise the same GPU source type as the Game View capture path.
        Graphics.Blit(patternTexture, pattern);
        RtcVideoSource source = null;
        try
        {
            using var room = new Room();
            Call(publisher, "CreateVideo", room);
            source = (RtcVideoSource)Get(publisher, "_videoSource");
            source.Start();
            var before = ReadFrame(publisher, source, pattern, false);
            var corrected = ReadFrame(publisher, source, pattern, true);
            if (!(Red(before[0]) && Green(before[1]) && Blue(before[2]) && Yellow(before[3])) &&
                !(Blue(before[0]) && Yellow(before[1]) && Red(before[2]) && Green(before[3])))
                throw new InvalidOperationException("The four-corner GPU pattern was not captured correctly.");
            if (!Same(corrected[0], before[2]) || !Same(corrected[1], before[3]) ||
                !Same(corrected[2], before[0]) || !Same(corrected[3], before[1]))
                throw new InvalidOperationException("Compensation must swap top/bottom without changing left/right.");
            Report.AppendLine("PASS: actual SDK readback bytes swap top/bottom and preserve left/right.");
            Report.AppendLine("Not tested here: server encoding, browser playback or other graphics backends.");
        }
        catch (Exception exception)
        {
            Report.AppendLine("FAIL: " + exception);
            Debug.LogException(exception);
        }
        finally
        {
            // This is an Edit Mode check. Dispose the SDK's Unity objects immediately before its
            // normal Dispose frees the native buffer/handle (its texture cleanup uses deferred Destroy).
            if (source != null)
            {
                source.Stop();
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                DestroySdkTexture(source, typeof(TextureVideoSource), "_flippedRT");
                DestroySdkTexture(source, typeof(RtcVideoSource), "_previewTexture");
            }
            Call(publisher, "ReleaseSession");
            pattern.Release();
            Object.DestroyImmediate(pattern);
            Object.DestroyImmediate(patternTexture);
            Object.DestroyImmediate(gameObject);
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(ReportPath, Report.ToString());
            Debug.Log("[LiveKitOrientationValidation] " + Report);
        }
    }

    private static Texture2D CreatePattern()
    {
        var texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Point;
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                Color color = y >= 4 ? (x < 4 ? Color.red : Color.green) :
                    (x < 4 ? Color.blue : Color.yellow);
                texture.SetPixel(x, y, color);
            }
        }
        texture.Apply();
        return texture;
    }

    private static Color32[] ReadFrame(LiveKitPublisher publisher, RtcVideoSource source,
        Texture pattern, bool flip)
    {
        var output = (RenderTexture)Get(publisher, "_outputTexture");
        typeof(LiveKitPublisher).GetMethod("CopyWithLetterbox", BindingFlags.Static | BindingFlags.NonPublic)
            .Invoke(null, new object[] { pattern, output, flip });
        source.GetType().GetMethod("Capture").Invoke(source, null);
        UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
        var slots = (Array)source.GetType().GetField("slots", PrivateInstance).GetValue(source);
        object ready = null;
        foreach (var slot in slots)
            if ((int)slot.GetType().GetField("State").GetValue(slot) == 2) ready = slot;
        if (ready == null) throw new InvalidOperationException("No completed GPU ring slot.");
        var pixels = (NativeArray<byte>)ready.GetType().GetField("Buffer").GetValue(ready);
        string format = typeof(RtcVideoSource).GetField("_bufferType", PrivateInstance).GetValue(source).ToString();
        Color32 topLeft = Pixel(pixels, format, 1, 1);
        Color32 topRight = Pixel(pixels, format, 6, 1);
        Color32 bottomLeft = Pixel(pixels, format, 1, 6);
        Color32 bottomRight = Pixel(pixels, format, 6, 6);
        Report.AppendLine($"Flip={flip}, {format}: row0/left={topLeft}, row0/right={topRight}, " +
            $"last/left={bottomLeft}, last/right={bottomRight}");
        source.GetType().GetMethod("SubmitReady").Invoke(source, new object[] { 10000d });
        return new[] { topLeft, topRight, bottomLeft, bottomRight };
    }

    private static Color32 Pixel(NativeArray<byte> data, string format, int x, int y)
    {
        int stride = format == "Rgb24" ? 3 : 4;
        int offset = (y * 8 + x) * stride;
        if (format == "Bgra") return new Color32(data[offset + 2], data[offset + 1], data[offset], 255);
        if (format == "Argb") return new Color32(data[offset + 1], data[offset + 2], data[offset + 3], 255);
        return new Color32(data[offset], data[offset + 1], data[offset + 2], 255);
    }

    private static bool Red(Color32 value) => value.r > 200 && value.g < 40 && value.b < 40;
    private static bool Green(Color32 value) => value.g > 200 && value.r < 40 && value.b < 40;
    private static bool Blue(Color32 value) => value.b > 200 && value.r < 40 && value.g < 40;
    private static bool Yellow(Color32 value) => value.r > 200 && value.g > 200 && value.b < 40;
    private static bool Same(Color32 left, Color32 right) =>
        Math.Abs(left.r - right.r) < 16 && Math.Abs(left.g - right.g) < 16 && Math.Abs(left.b - right.b) < 16;

    private static void DestroySdkTexture(RtcVideoSource source, Type owner, string name)
    {
        var field = owner.GetField(name, PrivateInstance);
        if (field.GetValue(source) is not Texture texture) return;
        if (texture is RenderTexture renderTexture) renderTexture.Release();
        Object.DestroyImmediate(texture);
        field.SetValue(source, null);
    }

    private static object Call(LiveKitPublisher publisher, string name, params object[] arguments) =>
        typeof(LiveKitPublisher).GetMethod(name, PrivateInstance).Invoke(publisher, arguments);

    private static object Get(LiveKitPublisher publisher, string name) =>
        typeof(LiveKitPublisher).GetField(name, PrivateInstance).GetValue(publisher);

    private static void Set(LiveKitPublisher publisher, string name, object value) =>
        typeof(LiveKitPublisher).GetField(name, PrivateInstance).SetValue(publisher, value);
}
