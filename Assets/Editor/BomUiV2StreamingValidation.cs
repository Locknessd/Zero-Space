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

    [MenuItem("Tools/Streaming/BOM/Validate UI v2 and 1440p Hardware Policy")]
    public static void Validate()
    {
        checks = 0;
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Offline 1440p policy validation");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        string[] names = { "LIVEKIT_VIDEO_WIDTH", "LIVEKIT_VIDEO_HEIGHT", "LIVEKIT_VIDEO_FPS",
            "LIVEKIT_VIDEO_BITRATE_KBPS", "LIVEKIT_VIDEO_CODEC", "LIVEKIT_VIDEO_ENCODER",
            "LIVEKIT_REQUIRE_HARDWARE", "LIVEKIT_VIDEO_SIMULCAST", "BOM_HUD_BOTTOM_INSET" };
        var previous = Array.ConvertAll(names, Environment.GetEnvironmentVariable);
        try
        {
            string[] values = { "2560", "1440", "60", "12000", "H264", "NVENC", "0", "0", "128" };
            for (int index = 0; index < names.Length; index++) Environment.SetEnvironmentVariable(names[index], values[index]);
            var publisher = root.AddComponent<LiveKitPublisher>();
            Call(publisher, "ApplyStreamingProfile");
            Require((Vector2Int)Get(publisher, "videoResolution") == new Vector2Int(2560, 1440),
                "1440p profile did not apply.");
            Require((int)Get(publisher, "framesPerSecond") == 60 && (int)Get(publisher, "bitrateKbps") == 12000,
                "Frame rate/bitrate target incorrect.");
            Require(!(bool)Get(publisher, "requireHardwareRendering") &&
                !(bool)Get(publisher, "requireHardwareEncoding"), "Hardware=0 was not read for both policies.");
            Call(publisher, "ValidateEncoderEvidence", "SimulcastEncoderAdapter (OpenH264, OpenH264, OpenH264)",
                "video/H264", (bool?)false, true);
            Require(Get(publisher, "_encoderRequirementFailure") == null && !(bool)Get(publisher, "_connectionLost"),
                "Explicit software fallback still stopped the session.");
            var options = (TrackPublishOptions)Call(publisher, "CreatePublishOptions");
            Require(options.VideoEncoder == VideoEncoderBackend.EncoderBackendNvenc &&
                options.VideoEncoding.MaxBitrate == 12000000 && options.VideoEncoding.MaxFramerate == 60 &&
                options.VideoCodec == LiveKit.Proto.VideoCodec.H264, "Requested encoder/options were changed or mislabeled.");
            Environment.SetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE", "1");
            Call(publisher, "ApplyStreamingProfile");
            Require((bool)Get(publisher, "requireHardwareRendering") && (bool)Get(publisher, "requireHardwareEncoding"),
                "Strict GPU policy did not apply.");
            Call(publisher, "ValidateEncoderEvidence", "NVIDIA H264 Encoder", "video/H264", (bool?)true, true);
            Require(Get(publisher, "_encoderRequirementFailure") == null, "Real NVIDIA evidence was rejected.");
            Call(publisher, "ValidateEncoderEvidence", "OpenH264", "video/H264", (bool?)false, true);
            Require(Get(publisher, "_encoderRequirementFailure") != null && (bool)Get(publisher, "_connectionLost"),
                "CPU encoding was accepted as required NVENC.");
            BomApprovedHudValidation.Validate();
            var ui = JObject.Parse(File.ReadAllText("Temp/BomPresentationUpgrade/approved-ui-validation.json"));
            Require(ui.Value<string>("status") == "PASS", "Real v2 HUD scene/geometry/preview validation failed.");
            report["status"] = "PASS";
            report["checks"] = checks;
            report["hudChecks"] = ui["checks"];
            report["scope"] = "Actual Editor preview and env/publish-policy checks; VPS NVENC and viewer FPS unmeasured.";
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
