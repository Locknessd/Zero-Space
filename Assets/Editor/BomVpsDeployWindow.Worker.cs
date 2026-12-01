using System;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;

public sealed partial class BomVpsDeployWindow
{
    private void Begin(string action)
    {
        bool replaceEnv = false;
        if (action == "deploy")
        {
            if (!EditorUtility.DisplayDialog("Deploy to " + profile.host + "?",
                "Upload this release, install missing userspace dependencies, configure X11/native, " +
                "stop the previous renderer, activate/start and check health? GPU drivers will not be replaced.",
                "Deploy", "Cancel")) return;
            if (!string.IsNullOrEmpty(profile.envPath))
            {
                replaceEnv = EditorUtility.DisplayDialog("Private runtime configuration",
                    "Use this renderer.env on the VPS? This explicitly allows replacing an existing production " +
                    "configuration in the new release. The old release retains its original file for rollback.",
                    "Use selected configuration", "Cancel");
                if (!replaceEnv) return;
            }
        }
        else if (action == "stop" || action == "restart")
        {
            if (!EditorUtility.DisplayDialog(action + " renderer?", "This interrupts the live stream on " + profile.host,
                "Continue", "Cancel")) return;
        }
        string executable = Path.GetFullPath("EditorTools/BomRendererDeploy/artifacts/win-x64/BomRendererDeploy.exe");
        if (!File.Exists(executable))
        {
            EditorUtility.DisplayDialog("Build deployment worker", "Run EditorTools/BomRendererDeploy/build-worker.ps1 " +
                "once with .NET SDK 10. The worker is Editor-only and is never included in the Linux Player.", "OK");
            return;
        }
        log.Clear();
        layerStatus = null;
        progress = 0;
        stage = "SSH Connection";
        var start = new ProcessStartInfo(executable) {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        worker?.Dispose();
        worker = new Process { StartInfo = start };
        worker.OutputDataReceived += (_, e) => { if (e.Data != null) messages.Enqueue(e.Data); };
        worker.ErrorDataReceived += (_, e) => { if (e.Data != null) messages.Enqueue(e.Data); };
        worker.Start();
        worker.BeginOutputReadLine();
        worker.BeginErrorReadLine();
        var request = JObject.FromObject(profile);
        request["action"] = action;
        request["passphrase"] = passphrase;
        request["replaceEnv"] = replaceEnv;
        request["boot"] = boot;
        worker.StandardInput.WriteLine(request.ToString(Formatting.None));
        worker.StandardInput.Flush();
        passphrase = "";
        EditorPrefs.SetString(Preference, UnityEngine.JsonUtility.ToJson(profile));
    }
}
