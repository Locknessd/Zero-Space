using System;
using System.IO;
using System.Linq;
using System.Text;
using FrankRetarget;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class BattleImageSceneSetup
{
    [MenuItem("Tools/Battle/Image Stage/Validate saved scene")]
    public static void ValidateSaved()
    {
        var scene = EditorSceneManager.OpenPreviewScene(Destination);
        try
        {
            Validate(scene);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    static void Validate(Scene scene)
    {
        var report = new StringBuilder();
        var game = Components<GameManager>(scene).Single();
        Require(game.leftCombat && game.rightCombat && game.positioningController &&
            game.uiManager && game.battleSfx && game.battleVfx, "Combat, positioning, UI, sound and VFX are bound.");
        var lighting = game.GetComponent<BattleLightingRig>();
        Require(lighting && lighting.key && lighting.key.isActiveAndEnabled && lighting.key.intensity > 0,
            "The image stage must retain active character lighting after the colosseum is removed.");
        var source = EditorSceneManager.OpenPreviewScene(Source);
        try
        {
            var original = Components<GameManager>(source).Single();
            Require(game.characterCatalog == original.characterCatalog, "Original character catalog is preserved.");
            Require(game.battleSfx.bank == original.battleSfx.bank, "Original audio timeline is preserved.");
            Require(game.battleVfx.timeline == original.battleVfx.timeline, "Original VFX timeline is preserved.");
            var fighters = new[] { game.leftCombat, game.rightCombat };
            var originals = new[] { original.leftCombat, original.rightCombat };
            for (int i = 0; i < fighters.Length; i++)
            {
                var actor = fighters[i];
                Require(actor.lightCombatMoves.Length > 0 && actor.lightCombatMoves.All(move => move.IsValid),
                    actor.name + " has valid light moves.");
                Require(actor.heavyCombatMoves.Length > 0 && actor.heavyCombatMoves.All(move => move.IsValid),
                    actor.name + " has valid heavy moves.");
                Require(actor.lightCombatMoves.Select(move => JsonUtility.ToJson(move))
                    .SequenceEqual(originals[i].lightCombatMoves.Select(move => JsonUtility.ToJson(move))) &&
                    actor.heavyCombatMoves.Select(move => JsonUtility.ToJson(move))
                    .SequenceEqual(originals[i].heavyCombatMoves.Select(move => JsonUtility.ToJson(move))),
                    actor.name + " retains the original move pools.");
                report.AppendLine(actor.name + ": " + actor.lightCombatMoves.Length + " light / " +
                    actor.heavyCombatMoves.Length + " heavy moves; position=" + actor.transform.position);
            }
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(source);
        }
        var stage = Components<BattleImageBackdrop>(scene).Single();
        Require(stage.texture && stage.image && stage.battleCamera, "Image stage references are bound.");
        var renderers = stage.image.GetComponents<MeshRenderer>();
        Require(renderers.Length == 1 && renderers[0].sharedMaterial.mainTexture == stage.texture,
            "Arena uses the single supplied image.");
        Require(!ShaderUtil.ShaderHasError(renderers[0].sharedMaterial.shader), "Image shader has no errors.");
        var shadow = stage.transform.Find("Invisible combat floor/Character shadows");
        Require(shadow && !ShaderUtil.ShaderHasError(shadow.GetComponent<MeshRenderer>().sharedMaterial.shader),
            "Invisible floor receives character shadows without drawing another arena surface.");
        var director = stage.battleCamera.GetComponent<FrankCinematicCamera>();
        Require(director.enabled && director.fixedBattleView, "Fixed view follows the battle.");
        Require(!stage.battleCamera.GetComponent<BattleCameraShake>().enabled, "Shake cannot rotate the camera.");
        Require(!scene.GetRootGameObjects().Any(item => item.name == "BOM Meme Plaza"), "Old 3D stage is removed.");
        Require(Components<MemeArena.MemeArenaStage>(scene).Length == 0 &&
            !scene.GetRootGameObjects().Any(item => item.name.StartsWith("MemeColosseum_Stage")),
            "Old colosseum prefabs must not cover the single image stage.");
        int missing = scene.GetRootGameObjects().Sum(root => root.GetComponentsInChildren<Transform>(true)
            .Sum(item => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(item.gameObject)));
        Require(missing == 0, "Scene has no missing scripts.");
        Require(EditorBuildSettings.scenes.Any(item => item.enabled && item.path == Destination),
            "New scene is enabled in Build Settings.");
        report.AppendLine("PASS: original gameplay bindings and move pools; single image stage; fixed camera; build entry.");
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/Validation.txt", report.ToString());
        Debug.Log(report.ToString());
    }

    static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
