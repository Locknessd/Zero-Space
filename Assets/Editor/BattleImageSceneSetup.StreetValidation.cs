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
    static void ValidateStreet(Scene scene)
    {
        var stage = Components<StreetBattleStage>(scene).Single();
        var game = Components<GameManager>(scene).Single();
        Require(Components<BattleImageBackdrop>(scene).Length == 0,
            "Street panorama must not follow or resize with the camera.");
        Require(stage.texture && stage.texture.width >= 8000 && stage.texture.mipmapCount > 1,
            "Street image must retain panoramic resolution and mipmaps.");
        Require(stage.panorama && stage.panorama.sharedMesh &&
            stage.panorama.transform.parent == stage.transform, "Street geometry must belong to the static world.");
        Require(stage.streetWidth > 50f && stage.horizontalLimits.y - stage.horizontalLimits.x > 30f &&
            stage.depthLimits.y - stage.depthLimits.x > 2f, "The street needs horizontal travel and real depth.");
        Require(stage.panorama.GetComponent<MeshRenderer>().sharedMaterial.mainTexture == stage.texture,
            "The painted street and buildings must share the supplied panorama.");
        var movement = game.GetComponent<StreetBattleMovement>();
        Require(movement && movement.stage == stage && movement.allowDepthMovement,
            "Local exploration controls must be connected.");
        var positioning = new SerializedObject(game.positioningController);
        Require(!positioning.FindProperty("lockDepthAxis").boolValue,
            "The old fixed lane must not overwrite depth movement.");
        var director = stage.battleCamera.GetComponent<FrankCinematicCamera>();
        Require(director.fixedBattleView && director.streetStage == stage,
            "The camera must follow the static street without rotating.");
        Require(game.uiManager && game.battleSfx && game.battleVfx && game.characterCatalog,
            "Battle presentation and character bindings must remain connected.");
        var source = EditorSceneManager.OpenPreviewScene(Destination);
        try
        {
            var original = Components<GameManager>(source).Single();
            var actors = new[] { game.leftCombat, game.rightCombat };
            var originals = new[] { original.leftCombat, original.rightCombat };
            for (int side = 0; side < actors.Length; side++)
            {
                Require(actors[side].lightCombatMoves.Select(move => JsonUtility.ToJson(move))
                    .SequenceEqual(originals[side].lightCombatMoves.Select(move => JsonUtility.ToJson(move))) &&
                    actors[side].heavyCombatMoves.Select(move => JsonUtility.ToJson(move))
                    .SequenceEqual(originals[side].heavyCombatMoves.Select(move => JsonUtility.ToJson(move))),
                    "Original light and heavy combat pools must be preserved.");
            }
            Require(game.characterCatalog == original.characterCatalog &&
                game.battleSfx.bank == original.battleSfx.bank &&
                game.battleVfx.timeline == original.battleVfx.timeline, "Original shared battle assets changed.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(source);
        }
        VerifyStreetCoverage(stage.battleCamera, stage);
        Directory.CreateDirectory(StreetOutput);
        File.WriteAllText(StreetOutput + "/Validation.txt", "PASS: fixed world panorama with a 3D ground plane; " +
            stage.texture.width + "x" + stage.texture.height + " texture; " + stage.streetWidth.ToString("F1") +
            " world units wide.\nWalk X=" + stage.horizontalLimits + "; Z=" + stage.depthLimits +
            ".\nOriginal combat pools, character catalog, audio/VFX and UI references retained.\n");
    }

    static void VerifyStreetCoverage(Camera camera, StreetBattleStage stage)
    {
        Bounds bounds = stage.panorama.sharedMesh.bounds;
        float top = stage.panorama.transform.TransformPoint(bounds.max).y;
        foreach (float x in new[] { .001f, .5f, .999f })
        foreach (float y in new[] { .001f, .5f, .999f })
        {
            Ray ray = camera.ViewportPointToRay(new Vector3(x, y, 0f));
            float distance = (stage.backWallZ - ray.origin.z) / ray.direction.z;
            Vector3 point = ray.GetPoint(distance);
            bool wall = distance > 0 && point.y >= stage.referenceFocus.y && point.y <= top &&
                Mathf.Abs(point.x - stage.referenceFocus.x) <= stage.streetWidth * .5f + .01f;
            distance = Mathf.Abs(ray.direction.y) > .00001f
                ? (stage.referenceFocus.y - ray.origin.y) / ray.direction.y : -1f;
            point = ray.GetPoint(distance);
            bool floor = distance > 0 && point.z >= stage.backWallZ && point.z <= stage.frontZ &&
                Mathf.Abs(point.x - stage.referenceFocus.x) <= stage.streetWidth * .5f + .01f;
            Require(wall || floor, "Camera exposes an empty edge of the street panorama.");
        }
    }
}
