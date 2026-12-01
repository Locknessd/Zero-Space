using System;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;

/// <summary>Runtime-only renderer credentials. Never serialized into a scene or build asset.</summary>
public static class BomRendererSettings
{
    [Serializable]
    private sealed class Settings
    {
        public bool enabled;
        public string socketUrl = "https://bom.0space.ai";
        public string rendererToken = "";
        public string tokenEndpoint = "https://bom.0space.ai/api/livekit/publisher-token";
    }

    public const string RoomName = "bom-arena-live";
    public static bool Enabled { get; private set; }
    public static string SocketUrl { get; private set; }
    public static string RendererToken { get; private set; }
    public static string TokenEndpoint { get; private set; }
    public static string RendererId { get; private set; }
    public static string PublisherIdentity => BomRendererSession.PublisherIdentity(RendererId);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Load()
    {
        var settings = new Settings();
        try
        {
            string directory = Path.GetDirectoryName(Application.dataPath);
            string path = Environment.GetEnvironmentVariable("BOM_RENDERER_CONFIG");
            if (string.IsNullOrWhiteSpace(path)) path = Path.Combine(directory, "BomRenderer.local.json");
            if (File.Exists(path))
                settings = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(path)) ?? settings;
        }
        catch (Exception)
        {
            settings.enabled = true;
            settings.rendererToken = "";
            Debug.LogError("[BOM] Cannot read renderer configuration. Check BomRenderer.local.json.");
        }
        string mode = Environment.GetEnvironmentVariable("BOM_RENDERER_MODE");
        Enabled = mode == null ? settings.enabled : mode == "1";
#if UNITY_WEBGL && !UNITY_EDITOR
        Enabled = false;
#endif
        SocketUrl = Environment.GetEnvironmentVariable("BOM_SOCKET_URL") ?? settings.socketUrl;
        RendererToken = Environment.GetEnvironmentVariable("BOM_RENDERER_TOKEN") ??
            Environment.GetEnvironmentVariable("RENDERER_TOKEN") ?? settings.rendererToken;
        TokenEndpoint = Environment.GetEnvironmentVariable("LIVEKIT_TOKEN_ENDPOINT") ?? settings.tokenEndpoint;
        RendererId = Environment.GetEnvironmentVariable("BOM_RENDERER_ID") ?? "";
        if (!BomRendererSession.ValidId(RendererId))
            Debug.LogError("[BOM] Invalid BOM_RENDERER_ID; use 1-32 ASCII letters, digits, _ or -.");
    }
}

/// <summary>Stage markers for Linux startup diagnostics; no gameplay or networking changes.</summary>
public static class BomLinuxStartupMarkers
{
#if UNITY_STANDALONE_LINUX && !UNITY_EDITOR
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Subsystems() => Debug.Log("[BOM Linux startup] Managed SubsystemRegistration reached.");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
    private static void Assemblies() => Debug.Log("[BOM Linux startup] Managed assemblies loaded.");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void BeforeScene() => Debug.Log("[BOM Linux startup] Before first scene.");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AfterScene() => Debug.Log("[BOM Linux startup] First scene loaded.");
#endif
}
