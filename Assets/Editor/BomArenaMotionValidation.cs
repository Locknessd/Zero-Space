using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class BomArenaMotionValidation
{
    [MenuItem("Tools/Streaming/BOM/Validate Long Battle Arena Stability")]
    public static void Validate()
    {
        const string folder = "Temp/BomPresentationUpgrade";
        Directory.CreateDirectory(folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var game = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<GameManager>(true))
                .Single();
            var a = game.leftCombat;
            var b = game.rightCombat;
            Require(a.Initialize() && b.Initialize(), "Fighter initialization failed.");
            var left = a.Animator.transform;
            var right = b.Animator.transform;
            var controller = game.positioningController;
            controller.SetFighters(null, null);
            controller.SetFighters(left, right);
            float center = controller.ArenaCenterX;
            var initialLeft = left.position;
            var initialRight = right.position;
            float maximumDrift = 0;
            float maximumGap = 0;
            for (int i = 0; i < 2000; i++)
            {
                // Model persistent displacement from mixed recovery/contact directions, not gameplay damage.
                left.position += Vector3.right * (.09f + i % 5 * .025f);
                right.position += Vector3.right * (.03f + i % 3 * .02f);
                if (i % 31 == 0) left.position += Vector3.right * 7;
                Require(controller.ConstrainArenaNow(), "Injected drift was not corrected.");
                float midpoint = (left.position.x + right.position.x) * .5f;
                maximumDrift = Mathf.Max(maximumDrift, Mathf.Abs(midpoint - center));
                maximumGap = Mathf.Max(maximumGap, Mathf.Abs(left.position.x - right.position.x));
                Require(maximumDrift < .0001f && maximumGap <= 4.0001f, "Arena drift/gap grew unbounded.");
                Require(left.position.y == initialLeft.y && right.position.y == initialRight.y &&
                    left.position.z == initialLeft.z && right.position.z == initialRight.z,
                    "Horizontal stabilization changed the floor/depth axes.");
            }
            left.position = initialLeft;
            right.position = initialRight;
            var move = game.BomMove(PlayerUI.Side.Left, 6);
            Require(move != null, "Missing unarmed move for the active-pair guard.");
            left.position = new Vector3(right.position.x + move.attackRange, left.position.y, left.position.z);
            Require(move != null && a.ExecuteAttack(move, b, false), "Could not start a real source animation pair.");
            var beforeLeft = left.position;
            var beforeRight = right.position;
            Require(!controller.ConstrainArenaNow() && left.position == beforeLeft && right.position == beforeRight,
                "Arena stabilization translated an active animation pair.");
            a.ResetCombat();
            b.ResetCombat();
            b.HoldServerDownPose();
            Require(b.IsServerDownPoseHeld, "Could not establish the held server KO pose.");
            beforeLeft = left.position;
            beforeRight = right.position;
            var hips = b.Animator.GetBoneTransform(HumanBodyBones.Hips);
            var heldHips = hips.position;
            Require(!controller.ConstrainArenaNow() && left.position == beforeLeft &&
                right.position == beforeRight && hips.position == heldHips, "Held KO pose was repositioned.");
            b.ClearServerDownPose();
            report["status"] = "PASS";
            report["simulatedRecoveryCycles"] = 2000;
            report["maximumCenterError"] = maximumDrift;
            report["maximumStandingGap"] = maximumGap;
            report["activeSourcePairProtected"] = true;
            report["serverDownPoseProtected"] = true;
            report["scope"] = "Injected persistent X drift on real scene fighters; real source-pair and KO guards.";
            Debug.Log("[BOM Arena] PASS: 2000 recovery cycles, active source pair and held KO protection.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogError("[BOM Arena] " + exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(folder + "/arena-validation.json", report.ToString());
        }
    }

    private static void Require(bool value, string reason)
    {
        if (!value) throw new InvalidOperationException(reason);
    }
}
