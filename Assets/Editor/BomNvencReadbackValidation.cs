using System;
using System.IO;
using System.Reflection;
using LiveKit;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Real GPU ring ownership/order/teardown checks; no production room or GPU encoder claims.</summary>
[InitializeOnLoad]
public static class BomNvencReadbackValidation
{
    private const string Request = "Temp/BomNvencReadback.request";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    static BomNvencReadbackValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Run();
    }

    [MenuItem("Tools/Streaming/BOM/Validate NVENC Policy and GPU Ring (Offline)")]
    public static void Run()
    {
        checks = 0;
        var report = new Newtonsoft.Json.Linq.JObject { ["scope"] = "Editor GPU, not VPS/NVENC performance" };
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("GPU ring validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        var camera = root.AddComponent<Camera>();
        var publisher = root.AddComponent<LiveKitPublisher>();
        try
        {
            Policy();
            Field(publisher, "streamCamera", camera);
            Field(publisher, "videoResolution", new Vector2Int(8, 8));
            using var room = new Room();
            Call(publisher, "CreateVideo", room);
            var source = (RtcVideoSource)Get(publisher, "_videoSource");
            var texture = (RenderTexture)Get(publisher, "_outputTexture");
            source.Start();
            for (int index = 0; index < 8; index++)
            {
                Clear(texture, index == 7 ? Color.blue : Color.red);
                Check((bool)Call(source, "Capture"), "Ring rejected a free slot.");
            }
            Check(!(bool)Call(source, "Capture"), "Ring exceeded its capacity.");
            var slots = (Array)Get(source, "slots");
            AsyncGPUReadback.WaitAllRequests(); // Test-only: actual requests must complete before byte inspection.
            for (int index = 0; index < 8; index++)
            {
                var buffer = (NativeArray<byte>)Public(slots.GetValue(index), "Buffer");
                Check(index == 7 ? buffer[2] > 200 && buffer[0] < 40 : buffer[0] > 200 && buffer[2] < 40,
                    "GPU slot overwritten while readback was pending.");
            }
            object oldest = slots.GetValue(0);
            oldest.GetType().GetField("State").SetValue(oldest, 1); // Simulate an older completion arriving late.
            Check((bool)Call(source, "SubmitReady", 10000d), "Newest frame was not submitted.");
            Check((long)Get(source, "lastSubmittedSequence") == 8, "Newest capture was not selected.");
            oldest.GetType().GetField("State").SetValue(oldest, 2);
            Check(!(bool)Call(source, "SubmitReady", 10000d), "An out-of-order older frame was submitted.");
            Check(!(bool)Call(source, "SubmitReady", 10000d), "Old frame was repeated after draining.");
            Check((bool)Call(source, "Capture"), "Drained slot was not reusable.");
            Call(source, "SubmitReady", -1d);
            // Dispose with a GPU request outstanding. Callback owns remaining resources until it completes.
            source.Dispose();
            source.Dispose();
            AsyncGPUReadback.WaitAllRequests();
            foreach (var slot in slots)
                Check(!((NativeArray<byte>)Public(slot, "Buffer")).IsCreated, "Pending GPU buffer leaked.");
            report["status"] = "PASS";
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = (exception.InnerException ?? exception).ToString();
            Debug.LogException(exception);
        }
        finally
        {
            Call(publisher, "ReleaseSession");
            Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(scene);
            report["checks"] = checks;
            Directory.CreateDirectory("Temp/BomNvenc60");
            File.WriteAllText("Temp/BomNvenc60/editor-ring-validation.json", report.ToString());
            Debug.Log("[BOM NVENC ring validation] " + report);
        }
    }

    private static void Policy()
    {
        var method = typeof(LiveKitPublisher).GetMethod("ClassifyEncoder", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (var item in new[] {
            new[] { "NVIDIA H264 Encoder", "video/H264", "true" },
            new[] { "SimulcastEncoderAdapter (NVIDIA H264 Encoder)", "video/H264", "true" },
            new[] { "libvpx", "video/VP8", "false" },
            new[] { "OpenH264", "video/H264", "false" },
            new[] { "", "video/H264", "unknown" },
            new[] { "unrecognized", "video/H264", "unknown" },
            new[] { "NVENC", "", "unknown" }
        })
            Check((string)method.Invoke(null, new object[] { item[0], item[1], null }) == item[2],
                "Encoder evidence was misclassified.");
        Check((string)method.Invoke(null, new object[] { "NVIDIA H264 Encoder", "video/H264", false }) == "false",
            "Negative hardware evidence was ignored.");
    }

    private static void Clear(RenderTexture target, Color color)
    {
        var previous = RenderTexture.active;
        RenderTexture.active = target;
        GL.Clear(false, true, color);
        RenderTexture.active = previous;
    }

    private static void Check(bool valid, string message)
    {
        checks++;
        if (!valid) throw new InvalidOperationException(message);
    }

    private static void Field(object owner, string name, object value) =>
        owner.GetType().GetField(name, Private).SetValue(owner, value);
    private static object Get(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
    private static object Public(object owner, string name) => owner.GetType().GetField(name).GetValue(owner);
    private static object Call(object owner, string name, params object[] args) =>
        owner.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
            .Invoke(owner, args);
}
