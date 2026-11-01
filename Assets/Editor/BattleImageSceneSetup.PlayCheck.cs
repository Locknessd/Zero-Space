using System;
using System.IO;
using System.Linq;
using FrankRetarget;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class BattleImageSceneSetup
{
    const string CheckKey = "BattleImageScene.PlayCheck";
    static double checkStarted;
    static bool moving;
    static Vector3 lastPosition;
    static int observedFrames;
    static int playedContacts;

    [MenuItem("Tools/Battle/Image Stage/Run play check")]
    public static void BeginPlayCheck()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Begin the check in Edit Mode.");
        Require(SceneManager.GetActiveScene().path == Destination, "Open the image battle scene first.");
        SessionState.SetInt(CheckKey, 1);
        SessionState.SetFloat(CheckKey + ".began", (float)EditorApplication.timeSinceStartup);
        File.WriteAllText(Output + "/PlayCheck.txt", "RUNNING");
        EditorApplication.EnterPlaymode();
    }

    static void PollPlayCheck()
    {
        int phase = SessionState.GetInt(CheckKey, 0);
        if (phase == 0 || !EditorApplication.isPlaying || EditorApplication.isPaused)
            return;
        try
        {
            Require(EditorApplication.timeSinceStartup - SessionState.GetFloat(CheckKey + ".began", 0) < 180,
                "Play check timed out.");
            var game = UnityEngine.Object.FindAnyObjectByType<GameManager>();
            if (!game || !game.IsReadyForBattleEvents)
                return;
            Require(string.IsNullOrEmpty(game.QueueError), game.QueueError);
            var camera = Camera.main;
            var director = camera.GetComponent<FrankCinematicCamera>();
            if (phase == 1)
            {
                if (!game.leftCombat.IsIdleAndSettled || !game.rightCombat.IsIdleAndSettled)
                    return;
                Capture(camera, "Idle_16x9.png", 1280, 720);
                Capture(camera, "Idle_4x3.png", 960, 720);
                Capture(camera, "Idle_portrait.png", 720, 1280);
                director.Apply(0, true);
                lastPosition = camera.transform.position;
                checkStarted = EditorApplication.timeSinceStartup;
                observedFrames = 0;
                moving = false;
                playedContacts = game.battleSfx.PlayedCueCount;
                game.DebugTriggerQ();
                SessionState.SetInt(CheckKey, 2);
                return;
            }
            Require(Quaternion.Angle(camera.transform.rotation, Quaternion.Euler(director.fixedViewEuler)) < .001f,
                "Camera rotation changed during combat.");
            Require(Mathf.Abs(camera.fieldOfView - director.fixedFieldOfView) < .001f,
                "Camera lens changed during combat.");
            foreach (Vector3 point in director.LastFramingPoints)
            {
                Vector3 viewport = camera.WorldToViewportPoint(point);
                Require(viewport.z > camera.nearClipPlane && viewport.x >= .04f && viewport.x <= .96f &&
                    viewport.y >= .04f && viewport.y <= .96f, "A fighter or weapon left the safe frame.");
            }
            moving |= (camera.transform.position - lastPosition).sqrMagnitude > .00001f;
            lastPosition = camera.transform.position;
            observedFrames++;
            if (phase == 2 && EditorApplication.timeSinceStartup - checkStarted > .4)
            {
                Capture(camera, "Combat.png", 1280, 720);
                SessionState.SetInt(CheckKey, 3);
            }
            if ((phase == 2 || phase == 3) && !game.IsEventQueueBusy &&
                game.leftCombat.IsIdleAndSettled && game.rightCombat.IsIdleAndSettled)
            {
                game.DebugTriggerE();
                SessionState.SetInt(CheckKey, 4);
            }
            else if (phase == 4 && !game.IsEventQueueBusy && game.leftCombat.IsIdleAndSettled &&
                game.rightCombat.IsIdleAndSettled)
            {
                Require(moving, "Camera did not translate during the exchanges.");
                Require(game.battleSfx.PlayedCueCount > playedContacts, "Combat did not play audio cues.");
                File.WriteAllText(Output + "/PlayCheck.txt", "PASS: both Q/E exchanges completed; no queue errors; " +
                    observedFrames + " frames with fixed rotation and FOV; camera translated; audio cues played.\n" +
                    "Captured 16:9, 4:3, portrait and combat previews.");
                SessionState.SetInt(CheckKey, 0);
                EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception exception)
        {
            SessionState.SetInt(CheckKey, 0);
            File.WriteAllText(Output + "/PlayCheck.txt", "FAIL: " + exception);
            Debug.LogException(exception);
            EditorApplication.ExitPlaymode();
        }
    }

    static void Capture(Camera camera, string name, int width, int height, string folder = null)
    {
        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var previous = camera.targetTexture;
        var active = RenderTexture.active;
        float aspect = camera.aspect;
        var director = camera.GetComponent<FrankCinematicCamera>();
        var backdrop = UnityEngine.Object.FindAnyObjectByType<BattleImageBackdrop>();
        var canvases = Components<Canvas>(camera.gameObject.scene)
            .Where(item => item.renderMode == RenderMode.ScreenSpaceOverlay).ToArray();
        try
        {
            camera.targetTexture = target;
            camera.aspect = (float)width / height;
            director.Apply(0, true);
            if (backdrop)
                backdrop.RefreshBackdrop();
            foreach (var canvas in canvases)
            {
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1f;
            }
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            File.WriteAllBytes((folder ?? Output) + "/" + name, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }
        finally
        {
            foreach (var canvas in canvases)
            {
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.worldCamera = null;
            }
            camera.targetTexture = previous;
            camera.aspect = aspect;
            director.Apply(0, true);
            if (backdrop)
                backdrop.RefreshBackdrop();
            RenderTexture.active = active;
            RenderTexture.ReleaseTemporary(target);
        }
    }
}
