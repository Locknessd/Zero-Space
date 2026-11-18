using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Observes player/scene lifetime. Never requests or prevents a quit or changes scenes.</summary>
public static class BomRendererLifecycle
{
    public static bool IsQuitting { get; private set; }
    private static int _processId;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void Reset()
    {
        Application.wantsToQuit -= ObserveQuitRequest;
        Application.quitting -= ObserveQuitting;
        SceneManager.sceneLoaded -= ObserveSceneLoaded;
        SceneManager.sceneUnloaded -= ObserveSceneUnloaded;
        SceneManager.activeSceneChanged -= ObserveActiveScene;
        IsQuitting = false;
        _processId = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Install()
    {
        if (!BomRendererSettings.Enabled) return;
        using (var process = System.Diagnostics.Process.GetCurrentProcess()) _processId = process.Id;
        Application.wantsToQuit += ObserveQuitRequest;
        Application.quitting += ObserveQuitting;
        SceneManager.sceneLoaded += ObserveSceneLoaded;
        SceneManager.sceneUnloaded += ObserveSceneUnloaded;
        SceneManager.activeSceneChanged += ObserveActiveScene;
        bool quitFlag = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-quit");
        Log("Installed marker=BOM_LIFECYCLE_20261112 build=" + Application.buildGUID +
            " Unity=" + Application.unityVersion + " batchMode=" + Application.isBatchMode +
            " quitArgument=" + quitFlag);
    }

    public static void Log(string message)
    {
        if (BomRendererSettings.Enabled && Application.isPlaying)
            Debug.Log("[BOM lifecycle] utc=" + DateTime.UtcNow.ToString("O") + " pid=" + _processId + " " + message);
    }

    private static bool ObserveQuitRequest()
    {
        // Unity does not expose the requester or OS signal through this event.
        Log("Application.wantsToQuit observed; accepting quit. Request origin is not exposed by Unity.");
        return true;
    }

    private static void ObserveQuitting()
    {
        IsQuitting = true;
        Log("Application.quitting observed; shutdown committed. Request origin remains unknown.");
    }

    private static void ObserveSceneLoaded(Scene scene, LoadSceneMode mode) =>
        Log("SceneLoaded path=" + scene.path + " mode=" + mode);

    private static void ObserveSceneUnloaded(Scene scene) => Log("SceneUnloaded path=" + scene.path);

    private static void ObserveActiveScene(Scene previous, Scene current) =>
        Log("ActiveSceneChanged from=" + previous.path + " to=" + current.path);
}
