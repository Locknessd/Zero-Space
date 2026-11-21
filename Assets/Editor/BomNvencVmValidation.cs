using System;
using System.IO;
using System.Reflection;
using LiveKit.Proto;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class BomNvencVmValidation
{
    private const string Folder = "Logs/NvencVm-20261121";
    private const string Request = "Temp/BomNvencVm.request";
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const BindingFlags Static = BindingFlags.NonPublic | BindingFlags.Static;
    private static int checks;

    static BomNvencVmValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        string command = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        Directory.CreateDirectory(Folder);
        var result = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        try
        {
            ValidatePolicy();
            BomNvencReadbackValidation.Run();
            CopyPass("Temp/BomNvenc60/editor-ring-validation.json", "ring-validation.json");
            BomStreamingValidation.Validate();
            CopyPass("Temp/BomStreamingUpgrade/editor-validation.json", "streaming-validation.json");
            BomUiV2StreamingValidation.Validate();
            CopyPass("Temp/BomUiV2/validation.json", "profile-hud-validation.json");
            if (command.StartsWith("build|", StringComparison.Ordinal))
            {
                string output = command.Substring(6);
                typeof(BomRendererBuild).GetMethod("Build", Static).Invoke(null,
                    new object[] { BuildTarget.StandaloneLinux64, output, BuildOptions.None });
                result["output"] = output;
            }
            result["status"] = "PASS";
            result["hardwareEncodingVerified"] = false;
            result["modePolicyChecks"] = checks;
        }
        catch (Exception exception)
        {
            result["status"] = "FAIL";
            result["error"] = exception.GetBaseException().ToString();
            Debug.LogException(exception.GetBaseException());
        }
        File.WriteAllText(Folder + "/editor-build-result.json", result.ToString());
    }

    private static void ValidatePolicy()
    {
        checks = 0;
        var parse = typeof(LiveKitPublisher).GetMethod("ParseEncoderMode", Static);
        var select = typeof(LiveKitPublisher).GetMethod("SelectEncoderBackend", Static);
        var auto = LiveKitPublisher.VideoEncoderMode.Auto;
        var software = LiveKitPublisher.VideoEncoderMode.Software;
        var required = LiveKitPublisher.VideoEncoderMode.NvencRequired;
        Check((LiveKitPublisher.VideoEncoderMode)parse.Invoke(null, new object[] { "NVENC_REQUIRED", "0", auto }) ==
            required, "Explicit required mode was disabled by a legacy 0 flag.");
        Check((LiveKitPublisher.VideoEncoderMode)parse.Invoke(null, new object[] { "AUTO", "1", software }) == auto,
            "Explicit AUTO was overridden by a stale legacy flag.");
        Check((LiveKitPublisher.VideoEncoderMode)parse.Invoke(null, new object[] { "SOFTWARE", "1", auto }) == software,
            "Software diagnostic mode was not preserved.");
        CheckBackend(select, auto, 3, 1, false, VideoEncoderBackend.EncoderBackendNvenc);
        CheckBackend(select, auto, 1, 1, false, VideoEncoderBackend.EncoderBackendSoftware);
        CheckBackend(select, auto, 3, 0, false, VideoEncoderBackend.EncoderBackendSoftware);
        CheckBackend(select, auto, 3, 1, true, VideoEncoderBackend.EncoderBackendSoftware);
        CheckBackend(select, software, 3, 1, false, VideoEncoderBackend.EncoderBackendSoftware);
        CheckBackend(select, required, 3, 1, true, VideoEncoderBackend.EncoderBackendNvenc);
        foreach (var unavailable in new[] { new uint[] { 0, 1 }, new uint[] { 1, 1 }, new uint[] { 3, 0 } })
        {
            bool rejected = false;
            try { select.Invoke(null, new object[] { required, unavailable[0], unavailable[1], false }); }
            catch (TargetInvocationException exception)
            {
                rejected = exception.InnerException is InvalidOperationException;
            }
            Check(rejected, "Required mode accepted an absent/unavailable NVIDIA backend.");
        }
    }

    private static void CheckBackend(MethodInfo method, LiveKitPublisher.VideoEncoderMode mode, uint flags,
        uint policy, bool latched, VideoEncoderBackend expected)
    {
        Check((VideoEncoderBackend)method.Invoke(null, new object[] { mode, flags, policy, latched }) == expected,
            "Wrong selected backend for synthetic mode/capability fixture.");
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void CopyPass(string path, string name)
    {
        var report = JObject.Parse(File.ReadAllText(path));
        File.Copy(path, Folder + "/" + name, true);
        if (report.Value<string>("status") != "PASS") throw new InvalidOperationException("Failed: " + path);
    }
}
