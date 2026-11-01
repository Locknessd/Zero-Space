using System;
using System.IO;
using System.Linq;
using FrankRetarget;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class BattleImageSceneSetup
{
    const string StreetCheckKey = "BattleStreetScene.PlayCheck";
    static Vector3[] streetVertices;
    static Vector2[] streetUV;
    static Matrix4x4 streetMatrix;
    static int streetFrames;
    static int streetAudioCues;
    static int streetBlockedInputs;

    [MenuItem("Tools/Battle/Street Stage/Run exploration and combat check")]
    public static void BeginStreetCheck()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Start the street check in Edit Mode.");
        Require(SceneManager.GetActiveScene().path == StreetDestination, "Open the street scene first.");
        SessionState.SetInt(StreetCheckKey, 1);
        SessionState.SetFloat(StreetCheckKey + ".began", (float)EditorApplication.timeSinceStartup);
        Directory.CreateDirectory(StreetOutput);
        File.WriteAllText(StreetOutput + "/PlayCheck.txt", "RUNNING");
        EditorApplication.EnterPlaymode();
    }

    static void PollStreetCheck()
    {
        int phase = SessionState.GetInt(StreetCheckKey, 0);
        if (phase == 0 || !EditorApplication.isPlaying || EditorApplication.isPaused)
            return;
        try
        {
            Require(EditorApplication.timeSinceStartup - SessionState.GetFloat(StreetCheckKey + ".began", 0) < 180,
                "Street play check timed out.");
            var game = Object.FindAnyObjectByType<GameManager>();
            if (!game || !game.IsReadyForBattleEvents)
                return;
            Require(string.IsNullOrEmpty(game.QueueError), game.QueueError);
            var stage = Object.FindAnyObjectByType<StreetBattleStage>();
            var movement = game.GetComponent<StreetBattleMovement>();
            var camera = stage.battleCamera;
            var director = camera.GetComponent<FrankCinematicCamera>();
            if (phase == 1)
            {
                if (!game.leftCombat.IsIdleAndSettled || !game.rightCombat.IsIdleAndSettled)
                    return;
                streetVertices = stage.panorama.sharedMesh.vertices;
                streetUV = stage.panorama.sharedMesh.uv;
                streetMatrix = stage.panorama.transform.localToWorldMatrix;
                CheckStreetExploration(game, stage, movement, director);
                streetFrames = 0;
                streetBlockedInputs = 0;
                streetAudioCues = game.battleSfx.PlayedCueCount;
                SessionState.SetInt(StreetCheckKey, 2);
                return;
            }
            Require(stage.panorama.transform.localToWorldMatrix == streetMatrix &&
                stage.panorama.sharedMesh.vertices.SequenceEqual(streetVertices) &&
                stage.panorama.sharedMesh.uv.SequenceEqual(streetUV), "The panorama moved or scrolled with the camera.");
            Require(Quaternion.Angle(camera.transform.rotation, Quaternion.Euler(director.fixedViewEuler)) < .001f &&
                Mathf.Abs(camera.fieldOfView - director.fixedFieldOfView) < .001f,
                "Street camera rotation or lens changed.");
            Require(Mathf.Abs(camera.transform.position.y - stage.referenceCameraPosition.y) < .001f &&
                Mathf.Abs(camera.transform.position.z - stage.referenceCameraPosition.z) < .001f,
                "The street camera must pan horizontally at a constant height and distance.");
            VerifyStreetCoverage(camera, stage);
            streetFrames++;
            if (game.IsEventQueueBusy)
            {
                Require(!movement.CanExplore && !movement.TryMove(PlayerUI.Side.Left, Vector2.left, 1f / 60f),
                    "Exploration controls interrupted the combat queue.");
                streetBlockedInputs++;
                if (streetBlockedInputs == 30)
                    Capture(camera, "Street_Combat.png", 1280, 720, StreetOutput);
            }
            if (!game.leftCombat.IsIdleAndSettled || !game.rightCombat.IsIdleAndSettled || game.IsEventQueueBusy)
                return;
            if (phase == 2)
            {
                Require(movement.TryMove(PlayerUI.Side.Left, Vector2.up, .1f),
                    "Could not begin an exchange directly from exploration.");
                game.DebugTriggerQ();
                SessionState.SetInt(StreetCheckKey, 3);
            }
            else if (phase == 3)
            {
                game.DebugTriggerE();
                SessionState.SetInt(StreetCheckKey, 4);
            }
            else if (phase == 4)
            {
                Require(streetBlockedInputs > 0 && game.battleSfx.PlayedCueCount > streetAudioCues,
                    "Combat and input ownership were not exercised.");
                File.WriteAllText(StreetOutput + "/PlayCheck.txt", "PASS: horizontal travel, near/far perspective, " +
                    "both street end stops and viewport coverage.\n" + streetFrames +
                    " combat frames with constant camera rotation/FOV and an unchanged world mesh/UVs.\n" +
                    "Q/E exchanges completed with audio; manual movement blocked during combat.\n");
                SessionState.SetInt(StreetCheckKey, 0);
                EditorApplication.ExitPlaymode();
            }
        }
        catch (Exception exception)
        {
            SessionState.SetInt(StreetCheckKey, 0);
            File.WriteAllText(StreetOutput + "/PlayCheck.txt", "FAIL: " + exception);
            Debug.LogException(exception);
            EditorApplication.ExitPlaymode();
        }
    }
}
