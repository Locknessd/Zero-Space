using System;
using System.IO;
using System.Reflection;
using LiveKit;
using LiveKit.Proto;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Offline policy and configured-output tests; does not claim real NVENC encoding.</summary>
[InitializeOnLoad]
public static class BomUiV2StreamingValidation
{
    private const string Folder = "Temp/BomUiV2";
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static int checks;
    static BomUiV2StreamingValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Folder + ".request") || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Folder + ".request");
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate UI v2 and Streaming Hardware Policy")]
    public static void Validate()
    {
        checks = 0;
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Offline streaming policy validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        string[] names = { "LIVEKIT_VIDEO_WIDTH", "LIVEKIT_VIDEO_HEIGHT", "LIVEKIT_VIDEO_FPS",
            "LIVEKIT_VIDEO_BITRATE_KBPS", "LIVEKIT_VIDEO_CODEC", "LIVEKIT_VIDEO_ENCODER",
            "LIVEKIT_REQUIRE_HARDWARE", "LIVEKIT_VIDEO_SIMULCAST", "BOM_HUD_BOTTOM_INSET",
            "LIVEKIT_REQUIRE_HARDWARE_RENDERING", "LIVEKIT_GPU_I420" };
        var previous = Array.ConvertAll(names, Environment.GetEnvironmentVariable);
        try
        {
            string[] values = { "1920", "1080", "60", "4500", "H264", "SOFTWARE", "0", "0", "128", null, "0" };
            for (int index = 0; index < names.Length; index++) Environment.SetEnvironmentVariable(names[index], values[index]);
            var publisher = root.AddComponent<LiveKitPublisher>();
            Call(publisher, "ApplyStreamingProfile");
            Require((Vector2Int)Get(publisher, "videoResolution") == new Vector2Int(1920, 1080),
                "1080p profile did not apply.");
            Require((int)Get(publisher, "framesPerSecond") == 60 && (int)Get(publisher, "bitrateKbps") == 4500,
                "Frame rate/bitrate target incorrect.");
            for (int index = 0; index < 4; index++) Environment.SetEnvironmentVariable(names[index], null);
            Call(publisher, "ApplyStreamingProfile");
            Require((Vector2Int)Get(publisher, "videoResolution") == new Vector2Int(1920, 1080) &&
                (int)Get(publisher, "bitrateKbps") == 4500, "Missing env did not apply 1080p/4500 defaults.");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_WIDTH", "2560");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_HEIGHT", "1440");
            Call(publisher, "ApplyStreamingProfile");
            Require((Vector2Int)Get(publisher, "videoResolution") == new Vector2Int(1920, 1080),
                "A stale 1440p environment escaped the 1080p output cap.");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_WIDTH", null);
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_HEIGHT", null);
            Require(!(bool)Get(publisher, "requireHardwareRendering") &&
                !(bool)Get(publisher, "requireHardwareEncoding"), "Hardware=0 was not read for both policies.");
            Call(publisher, "ValidateEncoderEvidence", "SimulcastEncoderAdapter (OpenH264, OpenH264, OpenH264)",
                "video/H264", (bool?)false, true);
            Require(Get(publisher, "_encoderRequirementFailure") == null && !(bool)Get(publisher, "_connectionLost"),
                "Explicit software fallback still stopped the session.");
            var options = (TrackPublishOptions)Call(publisher, "CreatePublishOptions");
            Require(options.VideoEncoder == VideoEncoderBackend.EncoderBackendSoftware &&
                options.VideoEncoding.MaxBitrate == 4500000 && options.VideoEncoding.MaxFramerate == 60 &&
                options.VideoCodec == LiveKit.Proto.VideoCodec.H264, "Requested encoder/options were changed or mislabeled.");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_ENCODER", "SOFTWARE");
            Environment.SetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE_RENDERING", "1");
            Call(publisher, "ApplyStreamingProfile");
            Call(publisher, "ValidateEncoderEvidence", "OpenH264", "video/H264", (bool?)false, true);
            options = (TrackPublishOptions)Call(publisher, "CreatePublishOptions");
            Require(options.VideoEncoder == VideoEncoderBackend.EncoderBackendSoftware &&
                Get(publisher, "_encoderRequirementFailure") == null, "Working software fallback was changed or stopped.");
            Require((bool)Get(publisher, "requireHardwareRendering") &&
                !(bool)Get(publisher, "requireHardwareEncoding"), "GPU rendering was coupled to NVENC enforcement.");
            var graphicsCheck = typeof(LiveKitPublisher).GetMethod("IsSoftwareGraphics",
                BindingFlags.Static | BindingFlags.NonPublic);
            Require((bool)graphicsCheck.Invoke(null, new object[] { "llvmpipe (LLVM)", "Mesa" }) &&
                !(bool)graphicsCheck.Invoke(null, new object[] { "NVIDIA RTX 3080 Ti", "NVIDIA Corporation" }),
                "Software graphics and NVIDIA hardware were not distinguished.");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_ENCODER", "NVENC");
            Environment.SetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE", "1");
            Call(publisher, "ApplyStreamingProfile");
            Require((bool)Get(publisher, "requireHardwareRendering") && (bool)Get(publisher, "requireHardwareEncoding"),
                "Legacy explicit strict NVENC did not map to the required hardware policy.");
            Call(publisher, "ValidateEncoderEvidence", "NVIDIA H264 Encoder", "video/H264", (bool?)true, true);
            Require(Get(publisher, "_encoderRequirementFailure") == null, "Real NVIDIA evidence was rejected.");
            Call(publisher, "ValidateEncoderEvidence", "OpenH264", "video/H264", (bool?)false, true);
            Require(Get(publisher, "_encoderRequirementFailure") != null && (bool)Get(publisher, "_connectionLost"),
                "NVENC_REQUIRED accepted actual CPU encoding.");
            Environment.SetEnvironmentVariable("LIVEKIT_VIDEO_ENCODER", "SOFTWARE");
            Environment.SetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE", "0");
            Call(publisher, "ApplyStreamingProfile");
            typeof(LiveKitPublisher).GetField("enableSimulcast", Private).SetValue(publisher, true);
            typeof(LiveKitPublisher).GetField("simulcastNativeReady", Private).SetValue(publisher, true);
            options = (TrackPublishOptions)Call(publisher, "CreatePublishOptions");
            Require(options.Simulcast && options.VideoEncoder == VideoEncoderBackend.EncoderBackendSoftware,
                "Configured software simulcast was not passed to the real SDK options.");
            BomApprovedHudValidation.Validate();
            var ui = JObject.Parse(File.ReadAllText("Temp/BomPresentationUpgrade/approved-ui-validation.json"));
            Require(ui.Value<string>("status") == "PASS", "Real v2 HUD scene/geometry/preview validation failed.");
            report["status"] = "PASS";
            report["checks"] = checks;
            report["hudChecks"] = ui["checks"];
            report["scope"] = "Editor profile/handles/HUD checks; actual three-layer FPS and combat unmeasured.";
            Debug.Log("[BOM UI v2] PASS: " + checks + " hardware/profile plus " + ui["checks"] + " HUD checks.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = (exception.InnerException ?? exception).ToString();
            Debug.LogException(exception);
        }
        finally
        {
            for (int index = 0; index < names.Length; index++) Environment.SetEnvironmentVariable(names[index], previous[index]);
            Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/validation.json", report.ToString());
        }
    }

    private static void Require(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }
    private static object Get(object owner, string name) => owner.GetType().GetField(name, Private).GetValue(owner);
    private static object Call(object owner, string name, params object[] values) =>
        owner.GetType().GetMethod(name, Private).Invoke(owner, values);
}
