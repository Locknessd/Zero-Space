using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Editor-only SSH client UI. Passphrases exist only in memory and an anonymous stdin pipe.</summary>
public sealed partial class BomVpsDeployWindow : EditorWindow
{
    [Serializable]
    private sealed class Profile
    {
        public string host = "";
        public int port = 22;
        public string user = "root";
        public string keyPath = "";
        public string remotePath = "/workspace/bom-renderer";
        public string buildPath = "";
        public string envPath = "";
    }

    private Profile profile = new Profile();
    private string passphrase = "";
    private bool boot;
    private Process worker;
    private readonly ConcurrentQueue<string> messages = new ConcurrentQueue<string>();
    private readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    private Vector2 scroll;
    private string stage = "Ready";
    private float progress;
    private JObject layerStatus;
    private bool Busy => worker != null && !worker.HasExited;
    private const string Preference = "BOM.VpsDeploy.Profile";

    // Legacy private SSH tooling retained for history. New releases deploy through the public bootstrap.
    public static void Open() => GetWindow<BomVpsDeployWindow>("BOM VPS Deployment");

    private void OnEnable()
    {
        profile = JsonUtility.FromJson<Profile>(EditorPrefs.GetString(Preference, "{}")) ?? new Profile();
        if (string.IsNullOrEmpty(profile.buildPath) && File.Exists("Library/BomRendererLatestBuild.txt"))
            profile.buildPath = File.ReadAllText("Library/BomRendererLatestBuild.txt").Trim();
        EditorApplication.update += Pump;
    }

    private void OnDisable()
    {
        EditorPrefs.SetString(Preference, JsonUtility.ToJson(profile));
        passphrase = "";
        EditorApplication.update -= Pump;
        if (Busy) worker.Kill();
        worker?.Dispose();
        worker = null;
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("BOM Arena — NVIDIA Linux Renderer", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Deploy uploads a complete release and runs setup/start/health with rollback. " +
            "Unknown or changed SSH host keys require review. Keys and passphrases are never uploaded or saved.",
            MessageType.Info);
        using (new EditorGUI.DisabledScope(Busy || EditorApplication.isCompiling))
        {
            profile.host = EditorGUILayout.TextField("VPS host", profile.host);
            profile.port = EditorGUILayout.IntField("SSH port", profile.port);
            profile.user = EditorGUILayout.TextField("SSH user", profile.user);
            FileField("Private SSH key", ref profile.keyPath, false);
            passphrase = EditorGUILayout.PasswordField("Key passphrase", passphrase);
            profile.remotePath = EditorGUILayout.TextField("Remote path", profile.remotePath);
            FileField("Linux build folder", ref profile.buildPath, true);
            FileField("Private renderer.env (optional)", ref profile.envPath, false);
            if (string.IsNullOrWhiteSpace(profile.envPath))
                EditorGUILayout.HelpBox("New VM: choose a local renderer.env containing BOM_RENDERER_TOKEN. " +
                    "Existing VPS: leave empty to retain its remote configuration.", MessageType.Info);
            boot = EditorGUILayout.Toggle("Enable boot startup (systemd)", boot);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Build Linux AUTO ZIP"))
                {
                    string path = EditorUtility.OpenFolderPanel("New Linux output folder", "Builds", "");
                    if (!string.IsNullOrEmpty(path))
                    {
                        BomRendererBuild.BuildLinuxTo(path);
                        profile.buildPath = path;
                    }
                }
                if (GUILayout.Button("Save non-secret profile"))
                    EditorPrefs.SetString(Preference, JsonUtility.ToJson(profile));
            }
            EditorGUILayout.HelpBox("One AUTO Linux package: setup selects NVIDIA/NVENC when available, " +
                "otherwise Mesa/OpenH264 on CPU. CPU 60 FPS remains a target, not a guarantee.", MessageType.Info);
            if (GUILayout.Button("DEPLOY TO VPS", GUILayout.Height(34))) Begin("deploy");
            using (new EditorGUILayout.HorizontalScope())
            {
                foreach (string action in new[] { "start", "stop", "restart", "status", "logs" })
                    if (GUILayout.Button(action == "logs" ? "View Logs" : action.ToUpperInvariant())) Begin(action);
            }
        }
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(stage, EditorStyles.boldLabel);
        DrawLayerStatus();
        Rect bar = GUILayoutUtility.GetRect(10, 18);
        EditorGUI.ProgressBar(bar, progress, Busy ? "Operation running" : "See measured result in log");
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.SelectableLabel(log.ToString(), EditorStyles.wordWrappedLabel,
            GUILayout.MinHeight(Mathf.Max(300, log.ToString().Split('\n').Length * 17)));
        EditorGUILayout.EndScrollView();
    }

    private static void FileField(string label, ref string value, bool directory)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            value = EditorGUILayout.TextField(label, value);
            if (!GUILayout.Button("Browse", GUILayout.Width(65))) return;
            string initialDirectory = PickerDirectory(value, directory);
            string picked = directory ? EditorUtility.OpenFolderPanel(label, initialDirectory, "") :
                EditorUtility.OpenFilePanel(label, initialDirectory, "");
            if (!string.IsNullOrEmpty(picked)) value = picked;
        }
    }

    internal static string PickerDirectory(string value, bool directory)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(value.Trim().Trim('"')));
                string candidate = directory ? full : Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(candidate) && Directory.Exists(candidate)) return candidate;
            }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Directory.Exists(desktop) ? desktop : Path.GetFullPath(".");
    }

    private void Pump()
    {
        while (messages.TryDequeue(out string message))
        {
            try
            {
                JObject data = JObject.Parse(message);
                if ((string)data["type"] == "layers")
                {
                    layerStatus = data["data"] as JObject;
                }
                else if ((string)data["type"] == "hostKey")
                {
                    bool changed = (bool)data["changed"];
                    bool accept = EditorUtility.DisplayDialog(changed ? "SSH HOST KEY CHANGED" : "Trust new SSH host?",
                        "Host: " + data["host"] + ":" + data["port"] + "\n" + data["algorithm"] + "\n" +
                        data["fingerprint"] + "\nPrevious: " + data["previous"] +
                        "\nVerify this fingerprint with your provider before accepting.", "Accept verified key", "Reject");
                    worker.StandardInput.WriteLine(new JObject { ["accept"] = accept }.ToString(Newtonsoft.Json.Formatting.None));
                    worker.StandardInput.Flush();
                }
                else
                {
                    stage = (string)data["stage"] ?? stage;
                    if ((double?)data["progress"] >= 0) progress = (float)data["progress"];
                    log.AppendLine(data.ToString(Newtonsoft.Json.Formatting.None));
                }
            }
            catch (Exception) { log.AppendLine(message); }
            if (log.Length > 60000) log.Remove(0, log.Length - 45000);
        }
        Repaint();
    }
}
