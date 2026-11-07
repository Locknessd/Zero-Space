using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class LiveKitPublisherSetup
{
    [MenuItem("Tools/Streaming/Start Local LiveKit Test (Windows)")]
    public static void StartLocalTest()
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string script = Path.Combine(projectRoot, "Tools", "LiveKitViewer", "Start-LocalTest.ps1");
        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = "-NoProfile -ExecutionPolicy Bypass -NoExit -File \"" + script + "\"",
            WorkingDirectory = projectRoot,
            UseShellExecute = true
        });
    }

    [MenuItem("Tools/Streaming/Start Local LiveKit Test (Windows)", true)]
    public static bool CanStartLocalTest()
    {
        return Application.platform == RuntimePlatform.WindowsEditor &&
            !EditorApplication.isPlayingOrWillChangePlaymode;
    }

    [MenuItem("Tools/Streaming/Add LiveKit Publisher to Active Scene")]
    public static void AddToActiveScene()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        foreach (var existing in Object.FindObjectsByType<LiveKitPublisher>(FindObjectsInactive.Include))
        {
            if (existing.gameObject.scene != scene) continue;
            Selection.activeGameObject = existing.gameObject;
            return;
        }
        var gameObject = new GameObject("LiveKitPublisher");
        Undo.RegisterCreatedObjectUndo(gameObject, "Add LiveKit Publisher");
        var publisher = Undo.AddComponent<LiveKitPublisher>(gameObject);
        var serialized = new SerializedObject(publisher);
        serialized.FindProperty("streamCamera").objectReferenceValue = Camera.main;
        serialized.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = gameObject;
    }
}
