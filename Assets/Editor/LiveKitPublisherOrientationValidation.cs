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
public static partial class LiveKitPublisherOrientationValidation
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
        Report.AppendLine("uvStartsAtTop=" + SystemInfo.graphicsUVStartsAtTop);
        var scene = EditorSceneManager.NewPreviewScene();
        var gameObject = new GameObject("LiveKit orientation validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(gameObject, scene);
        var camera = gameObject.AddComponent<Camera>();
        var publisher = gameObject.AddComponent<LiveKitPublisher>();
        Set(publisher, "streamCamera", camera);
        Set(publisher, "readbackRingSize", 2);
        var patternTexture = CreatePattern();
        var pattern = new RenderTexture(patternTexture.width, patternTexture.height, 0, RenderTextureFormat.ARGB32);
        pattern.Create();
        // Exercise the same GPU source type as the Game View capture path.
        Graphics.Blit(patternTexture, pattern);
        RtcVideoSource source = null;
        try
        {
            using var room = new Room();
            CheckOrientationPolicy();
            foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720),
                new Vector2Int(854, 480) })
            {
                Set(publisher, "videoResolution", size);
                Call(publisher, "CreateVideo", room);
                source = (RtcVideoSource)Get(publisher, "_videoSource");
                source.Start();
                bool effective = (bool)Get(publisher, "_captureFlip");
                if (size.x == 1920)
                {
                    var legacy = ReadFrame(publisher, source, pattern, true, false);
                    if (Application.platform == RuntimePlatform.WindowsEditor &&
                        SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 &&
                        SystemInfo.graphicsUVStartsAtTop && (!Blue(legacy[0]) || !Red(legacy[2])))
                        throw new InvalidOperationException("Could not reproduce the legacy D3D11 inversion.");
                }
                var corrected = ReadFrame(publisher, source, pattern, effective, true);
                if (!Red(corrected[0]) || !Green(corrected[1]) || !Blue(corrected[2]) || !Yellow(corrected[3]))
                    throw new InvalidOperationException("Corrected frame must be TOP red/green, BOTTOM blue/yellow.");
                source.Stop();
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                Call(publisher, "ReleaseSession");
                source = null;
            }
            Report.AppendLine("PASS: real GPU ring readback and native RGBA->I420 preserve TOP/BOTTOM at all three sizes.");
            Report.AppendLine("These are pre-encoder resolution probes, not negotiated outbound simulcast evidence.");
            Report.AppendLine("PENDING: standalone Game View, server encoding/browser playback and Linux GPU runtime.");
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

    private static Color32[] ReadFrame(LiveKitPublisher publisher, RtcVideoSource source,
        Texture pattern, bool flip, bool validateNative)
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
        int width = source.GetWidth(), height = source.GetHeight();
        Color32 topLeft = Pixel(pixels, format, width, width / 4, height / 4);
        Color32 topRight = Pixel(pixels, format, width, width * 3 / 4, height / 4);
        Color32 bottomLeft = Pixel(pixels, format, width, width / 4, height * 3 / 4);
        Color32 bottomRight = Pixel(pixels, format, width, width * 3 / 4, height * 3 / 4);
        Report.AppendLine($"{width}x{height} copyFlip={flip}, {format}: TOP={topLeft}/{topRight}; " +
            $"BOTTOM={bottomLeft}/{bottomRight}");
        if (validateNative)
        {
            CheckNativeI420(pixels, width, height);
            SaveCapturedPattern(pixels, width, height);
        }
        source.GetType().GetMethod("SubmitReady").Invoke(source, new object[] { 10000d });
        return new[] { topLeft, topRight, bottomLeft, bottomRight };
    }

    private static Color32 Pixel(NativeArray<byte> data, string format, int width, int x, int y)
    {
        int stride = format == "Rgb24" ? 3 : 4;
        int offset = (y * width + x) * stride;
        if (format == "Bgra") return new Color32(data[offset + 2], data[offset + 1], data[offset], 255);
        if (format == "Argb") return new Color32(data[offset + 1], data[offset + 2], data[offset + 3], 255);
        return new Color32(data[offset], data[offset + 1], data[offset + 2], 255);
    }

    private static bool Red(Color32 value) => value.r > 200 && value.g < 40 && value.b < 40;
    private static bool Green(Color32 value) => value.g > 200 && value.r < 40 && value.b < 40;
    private static bool Blue(Color32 value) => value.b > 200 && value.r < 40 && value.g < 40;
    private static bool Yellow(Color32 value) => value.r > 200 && value.g > 200 && value.b < 40;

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
