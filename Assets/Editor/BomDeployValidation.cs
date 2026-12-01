using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

/// <summary>Offline packaging/UI policy validation. Never contacts SSH, a backend or a room.</summary>
[InitializeOnLoad]
public static class BomDeployValidation
{
    private const string Request = "Temp/BomDeployValidation.request";
    static BomDeployValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Validate();
    }

    [MenuItem("Tools/BOM Renderer/Validate Deployment Package (Offline)")]
    public static void Validate()
    {
        int checks = 0;
        var result = new JObject { ["utc"] = DateTime.UtcNow.ToString("O"), ["vmValidation"] = "PENDING" };
        try
        {
            foreach (string value in new[] { "", " ", "\0invalid", "C:\\missing-bom-picker\\renderer.env" })
            {
                foreach (bool directory in new[] { false, true })
                {
                    string initial = BomVpsDeployWindow.PickerDirectory(value, directory);
                    if (!Directory.Exists(initial)) throw new Exception("File picker needs an existing initial folder.");
                    checks++;
                }
            }
            string project = Path.GetFullPath(".");
            if (BomVpsDeployWindow.PickerDirectory(project, true) != project ||
                BomVpsDeployWindow.PickerDirectory(Path.Combine(project, "renderer.env"), false) != project)
                throw new Exception("File picker did not retain an existing local folder.");
            checks++;
            foreach (string path in new[] { "renderer.env", "a/BomRenderer.local.json", "private.ppk", "secret.pem" })
            {
                bool rejected = false;
                try { BomDeployPackaging.RejectPrivatePath(path); }
                catch (BuildFailedException) { rejected = true; }
                if (!rejected) throw new Exception("Private packaging path was accepted: " + path);
                checks++;
            }
            foreach (string path in BomDeployPackaging.RootScripts)
            {
                if (!File.Exists(Path.Combine("Tools/BomRenderer", path))) throw new Exception("Missing " + path);
                checks++;
            }
            Type profile = typeof(BomVpsDeployWindow).GetNestedType("Profile", BindingFlags.NonPublic);
            if (profile == null || profile.GetFields().Any(field =>
                field.Name.IndexOf("passphrase", StringComparison.OrdinalIgnoreCase) >= 0))
                throw new Exception("Editor profile must never persist the key passphrase.");
            checks++;
            foreach (string path in new[] { "Tools/BomRenderer/Native/patch-encoder.py",
                "Tools/BomRenderer/Native/bom_nvenc_probe.inc", "Tools/BomRenderer/Deployment/deploy_release.py",
                "EditorTools/BomRendererDeploy/artifacts/win-x64/BomRendererDeploy.exe" })
            {
                if (!File.Exists(path)) throw new Exception("Missing deployment dependency: " + path);
                checks++;
            }
            result["status"] = "PASS";
        }
        catch (Exception error)
        {
            result["status"] = "FAIL";
            result["error"] = error.ToString();
        }
        result["checks"] = checks;
        Directory.CreateDirectory("Logs/DeployUpgrade-20261123");
        File.WriteAllText("Logs/DeployUpgrade-20261123/unity-deploy-validation.json", result.ToString());
        Debug.Log("[BOM Deploy Validation] " + result);
    }
}
