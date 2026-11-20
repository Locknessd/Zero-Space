using System;
using System.IO;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Real Editor GPU/FFI/PCM checks and Linux build; never joins a production room.</summary>
[InitializeOnLoad]
public static class BomOpenH264RestoreValidation
{
    private const string Request = "Temp/BomOpenH264Restore.request";
    private const string Reports = "Logs/OpenH264Restore-20261121";

    static BomOpenH264RestoreValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        string command = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        Execute(command);
    }

    public static void BatchValidateAndBuild()
    {
        Validate();
        BomRendererBuild.BatchLinux();
    }

    private static void Execute(string command)
    {
        Directory.CreateDirectory(Reports);
        var result = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        try
        {
            Validate();
            if (command.StartsWith("build|", StringComparison.Ordinal))
            {
                string output = command.Substring(6);
                typeof(BomRendererBuild).GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { BuildTarget.StandaloneLinux64, output, BuildOptions.None });
                result["output"] = output;
            }
            result["status"] = "PASS";
        }
        catch (Exception exception)
        {
            result["status"] = "FAIL";
            result["error"] = exception.GetBaseException().ToString();
            Debug.LogException(exception.GetBaseException());
        }
        File.WriteAllText(Reports + "/editor-build-result.json", result.ToString());
    }

    private static void Validate()
    {
        Directory.CreateDirectory(Reports);
        BomNvencReadbackValidation.Run();
        CopyPass("Temp/BomNvenc60/editor-ring-validation.json", "ring-validation.json");
        BomStreamingValidation.Validate();
        CopyPass("Temp/BomStreamingUpgrade/editor-validation.json", "streaming-validation.json");
        BomUiV2StreamingValidation.Validate();
        CopyPass("Temp/BomUiV2/validation.json", "profile-hud-validation.json");
        Debug.Log("[OpenH264 restore] Offline checks passed. Combat, three native layers and viewer FPS unmeasured.");
    }

    private static void CopyPass(string source, string name)
    {
        var report = JObject.Parse(File.ReadAllText(source));
        File.Copy(source, Reports + "/" + name, true);
        if (report.Value<string>("status") != "PASS")
            throw new InvalidOperationException("Restoration validation failed: " + source);
    }
}
