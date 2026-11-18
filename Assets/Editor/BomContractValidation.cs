using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Loopback-only real Socket.IO transport retry test plus contract option checks.</summary>
[InitializeOnLoad]
public static class BomContractValidation
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string DirectoryPath = "Temp/BomContractV2";
    private static bool running;

    static BomContractValidation()
    {
        EditorApplication.update += Poll;
        RestoreEnvironment();
    }

    private static readonly string[] EnvironmentKeys = {
        "BOM_RENDERER_MODE", "BOM_RENDERER_TOKEN", "BOM_SOCKET_URL", "BOM_RENDERER_CONFIG"
    };

    private static void RestoreEnvironment()
    {
        if (!SessionState.GetBool("BOM.Contract.EnvActive", false)) return;
        foreach (string key in EnvironmentKeys)
        {
            string value = SessionState.GetString("BOM.Contract.Old." + key, "<unset>");
            Environment.SetEnvironmentVariable(key, value == "<unset>" ? null : value);
            SessionState.EraseString("BOM.Contract.Old." + key);
        }
        SessionState.SetBool("BOM.Contract.EnvActive", false);
    }

    private static void Poll()
    {
        const string request = "Temp/BomContractValidation.request";
        if (running || !File.Exists(request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        bool auth = File.ReadAllText(request).Trim() == "auth";
        File.Delete(request);
        RunCase(auth);
    }

    [MenuItem("Tools/Streaming/BOM/Validate Contract Reconnect (Loopback Fixture)")]
    public static void Run() => RunCase(false);

    private static async void RunCase(bool auth)
    {
        if (running || EditorApplication.isPlayingOrWillChangePlaymode) return;
        running = true;
        var report = new JObject { ["scope"] = "Loopback Socket.IO fixture, not production backend" };
        var previous = new Dictionary<string, string>();
        GameObject root = null;
        WebSocketManager socket = null;
        EditorApplication.CallbackFunction pump = null;
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            foreach (string key in EnvironmentKeys)
            {
                previous[key] = Environment.GetEnvironmentVariable(key);
                SessionState.SetString("BOM.Contract.Old." + key, previous[key] ?? "<unset>");
            }
            SessionState.SetBool("BOM.Contract.EnvActive", true);
            string port = File.ReadAllText(DirectoryPath + "/socket-port.txt").Trim();
            string url = "http://127.0.0.1:" + int.Parse(port);
            if (!new Uri(url).IsLoopback) throw new InvalidOperationException("Only loopback fixtures allowed.");
            Environment.SetEnvironmentVariable("BOM_RENDERER_MODE", "1");
            Environment.SetEnvironmentVariable("BOM_RENDERER_TOKEN", "public-loopback-fixture-token");
            Environment.SetEnvironmentVariable("BOM_SOCKET_URL", url);
            Environment.SetEnvironmentVariable("BOM_RENDERER_CONFIG", DirectoryPath + "/fixture-no-config.json");
            typeof(BomRendererSettings).GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null);
            root = new GameObject("BOM loopback socket validation");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
            var publisher = root.AddComponent<LiveKitPublisher>();
            typeof(LiveKitPublisher).GetField("enableSimulcast", Private).SetValue(publisher, true);
            var validation = new object[] { "" };
            bool valid = (bool)typeof(LiveKitPublisher).GetMethod("TryValidateConfiguration", Private)
                .Invoke(publisher, validation);
            if (valid || !((string)validation[0]).Contains("native FFI extension"))
                throw new InvalidOperationException("Simulcast bypassed the native capability check.");
            report["native_capability_guard"] = "PASS; no custom-layer runtime claim";
            socket = root.AddComponent<WebSocketManager>();
            var update = typeof(WebSocketManager).GetMethod("Update", Private);
            pump = () => update.Invoke(socket, null);
            EditorApplication.update += pump;
            typeof(WebSocketManager).GetMethod("StartBomReconnectLoop", Private).Invoke(socket, null);
            double deadline = EditorApplication.timeSinceStartup + 30;
            JObject observations = null;
            while (EditorApplication.timeSinceStartup < deadline)
            {
                try { observations = JObject.Parse(File.ReadAllText(DirectoryPath + "/socket-observations.json")); }
                catch (IOException) { }
                catch (Newtonsoft.Json.JsonException) { }
                if (auth && (bool)typeof(WebSocketManager).GetField("_bomAuthFailed", Private).GetValue(socket)) break;
                if (!auth && observations?["subscriptions"] is JArray items && items.Count >= 2) break;
                await Task.Delay(30);
            }
            if (auth)
            {
                if (!(bool)typeof(WebSocketManager).GetField("_bomAuthFailed", Private).GetValue(socket))
                    throw new InvalidOperationException("Socket authentication error was not classified as permanent.");
                await Task.Delay(1300);
                observations = JObject.Parse(File.ReadAllText(DirectoryPath + "/socket-observations.json"));
                if (((JArray)observations["attempts"]).Count != 1)
                    throw new InvalidOperationException("Socket retried rejected credentials.");
                report["status"] = "PASS";
                report["auth_rejection_stops_retry"] = true;
                report["observations"] = observations;
                return;
            }
            var subscriptions = observations?["subscriptions"] as JArray;
            if (subscriptions == null || subscriptions.Count < 2)
                throw new TimeoutException("No resubscription after HTTP 502 and transport close.");
            if (subscriptions[0].Value<long>("afterSequence") != 0 ||
                subscriptions[1].Value<long>("afterSequence") != 42 ||
                subscriptions.Any(item => item.Value<string>("matchId") != "current" ||
                    item.Value<string>("role") != "RENDERER"))
                throw new InvalidOperationException("Replay cursor or renderer subscription was lost.");
            var attempts = (JArray)observations["attempts"];
            if (attempts.Count < 3 || attempts[1].Value<double>() - attempts[0].Value<double>() < .8 ||
                attempts[2].Value<double>() - attempts[1].Value<double>() < 1.8)
                throw new InvalidOperationException("Reconnect spun without bounded backoff.");
            var delay = typeof(WebSocketManager).GetMethod("BomRetryDelay", BindingFlags.Static | BindingFlags.NonPublic);
            foreach (var pair in new[] { (1, 1d), (2, 2d), (3, 5d), (4, 10d), (10000, 15d) })
                if ((double)delay.Invoke(null, new object[] { pair.Item1 }) != pair.Item2)
                    throw new InvalidOperationException("Unbounded or wrong backoff.");
            report["status"] = "PASS";
            report["observations"] = observations;
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = (exception.InnerException ?? exception).Message;
        }
        finally
        {
            if (pump != null) EditorApplication.update -= pump;
            if (socket) await socket.DisconnectAsync();
            if (root) UnityEngine.Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(preview);
            foreach (var pair in previous) Environment.SetEnvironmentVariable(pair.Key, pair.Value);
            RestoreEnvironment();
            typeof(BomRendererSettings).GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null);
            running = false;
            File.WriteAllText(DirectoryPath + (auth ? "/auth-validation.json" : "/socket-validation.json"),
                report.ToString());
            Debug.Log("[BOM Contract] " + report);
        }
    }
}
