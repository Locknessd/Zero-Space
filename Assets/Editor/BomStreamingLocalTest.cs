using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

/// <summary>Isolated Play-mode test. Uses a private local server/room, never the production backend.</summary>
[InitializeOnLoad]
public static partial class BomStreamingLocalTest
{
    private const string Prefix = "BOM.LocalAV.";
    private const string ScenePath = "Assets/BomStreamingLocalTest.unity";
    private const string DirectoryPath = "Temp/BomStreamingUpgrade/LocalAV";
    private const string Url = "ws://127.0.0.1:7891";
    static BomStreamingLocalTest()
    {
        EditorApplication.update += Poll;
        EditorApplication.playModeStateChanged += OnPlayMode;
    }

    private static void Poll()
    {
        const string request = "Temp/BomStreamingLocalTest.request";
        if (!File.Exists(request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(request);
        Start();
    }

    [MenuItem("Tools/Streaming/BOM/Test Audio Video on Isolated Local Server")]
    public static void Start()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Prefix + "active", false)) return;
        string server = Path.GetFullPath("Temp/LiveKitViewer/server-1.13.11/livekit-server.exe");
        if (!File.Exists(server)) throw new FileNotFoundException("Start/download the local test server first.", server);
        if (File.Exists(ScenePath)) throw new InvalidOperationException("Local test scene path already exists; inspect it first.");
        var probe = new TcpListener(IPAddress.Loopback, 7891);
        try { probe.Start(); }
        finally { probe.Stop(); }
        Directory.CreateDirectory(DirectoryPath);
        string config = Path.GetFullPath(DirectoryPath + "/server.yaml");
        File.WriteAllText(config, "port: 7891\nrtc:\n  tcp_port: 7892\n  udp_port: 7893\n  node_ip: 127.0.0.1\n");
        var process = new Process
        {
            StartInfo = new ProcessStartInfo(server, "--dev --bind 127.0.0.1 --config \"" + config + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        process.OutputDataReceived += (_, args) => { };
        process.ErrorDataReceived += (_, args) => { };
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        SessionState.SetInt(Prefix + "serverPid", process.Id);
        SessionState.SetString(Prefix + "serverPath", server);
        SessionState.SetString(Prefix + "oldMode", Environment.GetEnvironmentVariable("BOM_RENDERER_MODE") ?? "<unset>");
        SessionState.SetString(Prefix + "oldStartScene", AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
        SessionState.SetBool(Prefix + "oldMute", EditorUtility.audioMasterMute);
        SessionState.SetString(Prefix + "room", "stream-check-" + Guid.NewGuid().ToString("N"));
        SessionState.SetBool(Prefix + "active", true);
        try
        {
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorSceneManager.CloseScene(scene, true);
            SceneManager.SetActiveScene(previous);
            Environment.SetEnvironmentVariable("BOM_RENDERER_MODE", "0");
            var fixtureScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath);
            if (!fixtureScene) throw new InvalidOperationException("Cannot load the isolated fixture scene.");
            EditorSceneManager.playModeStartScene = fixtureScene;
            EditorUtility.audioMasterMute = false;
            EditorApplication.isPlaying = true;
        }
        catch { Restore(); throw; }
    }

    private static void OnPlayMode(PlayModeStateChange change)
    {
        if (!SessionState.GetBool(Prefix + "active", false)) return;
        if (change == PlayModeStateChange.EnteredPlayMode)
        {
            var gameView = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
            if (gameView != null) EditorWindow.GetWindow(gameView).Focus();
            Run();
        }
        if (change == PlayModeStateChange.EnteredEditMode) Restore();
    }

    private static void Restore()
    {
        string old = SessionState.GetString(Prefix + "oldMode", "<unset>");
        Environment.SetEnvironmentVariable("BOM_RENDERER_MODE", old == "<unset>" ? null : old);
        EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(
            SessionState.GetString(Prefix + "oldStartScene", ""));
        EditorUtility.audioMasterMute = SessionState.GetBool(Prefix + "oldMute", false);
        SessionState.SetBool(Prefix + "active", false);
        try
        {
            using var process = Process.GetProcessById(SessionState.GetInt(Prefix + "serverPid", -1));
            if (process.MainModule.FileName.Equals(SessionState.GetString(Prefix + "serverPath", ""),
                StringComparison.OrdinalIgnoreCase)) process.Kill();
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        AssetDatabase.DeleteAsset(ScenePath);
        Debug.Log("[BOM Local AV] Restored renderer mode and previous Play-mode start scene.");
    }

    private static string Token(string room, string identity, bool publisher)
    {
        string Base64(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var grant = new JObject
        {
            ["roomJoin"] = true, ["room"] = room, ["canPublish"] = publisher, ["canSubscribe"] = !publisher,
            ["canPublishData"] = false
        };
        if (publisher) grant["canPublishSources"] = new JArray("camera", "microphone");
        var claims = new JObject
        {
            ["iss"] = "devkey", ["sub"] = identity,
            ["exp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600, ["video"] = grant
        };
        string message = Base64(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}")) + "." +
            Base64(Encoding.UTF8.GetBytes(claims.ToString(Newtonsoft.Json.Formatting.None)));
        // LiveKit's public --dev credentials; used only by this private loopback test process.
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes("secret"));
        return message + "." + Base64(hmac.ComputeHash(Encoding.UTF8.GetBytes(message)));
    }
}
