using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Uses isolated fighter clones, including in Play mode. Never drives the running match or its FX.</summary>
[InitializeOnLoad]
public static partial class BomDownPoseValidation
{
    private const string Request = "Temp/BomDownPoseValidation.request";
    private const string Output = "Temp/BomDownPoseValidation";
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static int checks;

    static BomDownPoseValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        File.Delete(Request);
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate Grounded KO Poses")]
    public static void Validate()
    {
        checks = 0;
        Directory.CreateDirectory(Output);
        var report = new JObject();
        var cases = new JArray();
        var loaded = UnityEngine.Object.FindObjectsByType<GameManager>(FindObjectsInactive.Include)
            .FirstOrDefault(g => g.leftCombat && g.rightCombat);
        var scene = default(UnityEngine.SceneManagement.Scene);
        var previousPositioning = CombatPositioningController.Instance;
        bool previousMode = BomRendererSettings.Enabled;
        try
        {
            if (!loaded)
            {
                scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
                loaded = scene.GetRootGameObjects().SelectMany(root =>
                    root.GetComponentsInChildren<GameManager>(true)).Single();
            }
            // A synchronous clone-only probe must not constrain live fighters through this singleton.
            typeof(CombatPositioningController).GetProperty("Instance").SetValue(null, null);
            typeof(BomRendererSettings).GetProperty("Enabled").SetValue(null, true);
            for (int side = 0; side < 2; side++)
            {
                var attacker = side == 0 ? loaded.leftCombat : loaded.rightCombat;
                var receiver = side == 0 ? loaded.rightCombat : loaded.leftCombat;
                foreach (string move in new[] { "Light_1", "combo_02", "Heavy_2", "Heavy_7",
                    "Frank_GreatSword_Attack_Execution3" })
                    cases.Add(ValidateFinish(attacker, receiver, move));
                cases.Add(ValidateFallback(receiver));
                cases.Add(ValidateZeroHpRecovery(attacker, receiver, "Heavy_7", true));
                cases.Add(ValidateZeroHpRecovery(attacker, receiver, "Light_1", true));
                cases.Add(ValidateZeroHpRecovery(attacker, receiver, "Heavy_7", false));
            }
            ValidateDestroyedCombatCleanup(loaded.leftCombat, loaded.rightCombat);
            ValidatePublisherDiagnosticRedaction();
            report["status"] = "PASS";
            report["zeroHpGetUpGuard"] = true;
            Debug.Log("[BOM KO] PASS: grounded source finishes, fallback, repeated hold, " +
                "zero-HP get-up guard, successful completion, revive and reset on both avatars.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.GetBaseException().Message;
            Debug.LogError("[BOM KO] " + exception.GetBaseException().Message);
        }
        finally
        {
            typeof(CombatPositioningController).GetProperty("Instance").SetValue(null, previousPositioning);
            typeof(BomRendererSettings).GetProperty("Enabled").SetValue(null, previousMode);
            if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
            report["checks"] = checks;
            report["cases"] = cases;
            report["scope"] = "Native isolated clones and GPU pose previews. " +
                "No live match, timing signal or asset write.";
            File.WriteAllText(Output + "/report.json", report.ToString());
        }
    }

    private static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new InvalidOperationException(message);
    }

    private static void ValidateDestroyedCombatCleanup(CharacterCombat source, CharacterCombat target)
    {
        using var fixture = new PoseFixture(source, target);
        var destroyed = fixture.Target;
        UnityEngine.Object.DestroyImmediate(destroyed.gameObject);
        Check(destroyed == null && !ReferenceEquals(destroyed, null), "Expected a destroyed Unity wrapper.");
        destroyed.ResetCombat();
        destroyed.ResetCombatKeepingServerDownPose();
        Check(true, "Destroyed combat cleanup returned without calling native Component bindings.");
    }

    private static void ValidatePublisherDiagnosticRedaction()
    {
        var redact = typeof(LiveKitPublisher).GetMethod("RedactDiagnostic",
            BindingFlags.Static | BindingFlags.NonPublic);
        Check(redact != null, "Publisher log redaction method missing.");
        const string secret = "fixture-renderer-secret";
        const string jwt = "eyJhbGciOiJIUzI1NiJ9.eyJyb29tIjoiZml4dHVyZSJ9.c2ln";
        string text = "Authorization: Bearer fixture-bearer; token=" + jwt + " secret=" + secret +
            "\n at CaptureVideo()";
        string sanitized = (string)redact.Invoke(null, new object[] { text, new[] { secret } });
        Check(!sanitized.Contains(secret) && !sanitized.Contains(jwt) && !sanitized.Contains("fixture-bearer"),
            "A publisher credential survived diagnostic redaction.");
        Check(sanitized.Contains("at CaptureVideo()"), "Redaction removed the useful stack trace.");
        var endpoint = typeof(LiveKitPublisher).GetMethod("SafeEndpoint", BindingFlags.Static | BindingFlags.NonPublic);
        string url = (string)endpoint.Invoke(null,
            new object[] { "https://user:password@example.invalid/token?access_token=fixture#fragment" });
        Check(url == "https://example.invalid/token", "Endpoint logging exposes user info, query or fragment.");
    }

    private static JObject ValidateFinish(CharacterCombat originalAttacker, CharacterCombat originalReceiver,
        string name)
    {
        using var fixture = new PoseFixture(originalAttacker, originalReceiver);
        var source = fixture.Source;
        var target = fixture.Target;
        var move = source.lightCombatMoves.Concat(source.heavyCombatMoves).Single(m => m.moveName == name);
        source.Animator.transform.position = new Vector3(-move.attackRange / 2, 0, 0);
        target.Animator.transform.position = new Vector3(move.attackRange / 2, 0, 0);
        Check(source.ExecuteAttack(move, target, false), "Cannot begin source pair " + name);
        var playback = source.SourcePlayback;
        playback.EvaluateAt(playback.Duration);
        var bones = Enumerable.Range(0, (int)HumanBodyBones.LastBone)
            .Select(i => target.Animator.GetBoneTransform((HumanBodyBones)i)).Where(bone => bone).Distinct().ToArray();
        var expected = bones.Select(bone => bone.position).ToArray();
        float beforeFloor = SkinMinimum(target);
        bool downEndpoint = TorsoUp(target) <= .75f;
        typeof(FrankRetarget.FrankBattlePairPlayback).GetMethod("CompleteSourceMotion", Private)
            .Invoke(playback, null);
        Check(target.HasServerDownPose == downEndpoint,
            "Source completion did not distinguish standing and down endpoints: " + name);
        target.ResetCombat();
        source.ResetCombat();
        target.HoldServerDownPose();
        Check(target.IsDead && target.IsServerDownPoseHeld && !target.IsBusy && !target.Animator.enabled,
            "Server KO did not hold the receiver.");
        float error = bones.Select((bone, index) => Vector3.Distance(bone.position, expected[index])).Max();
        if (downEndpoint) Check(error < .001f, "KO changed the authored endpoint: " + name + " error=" + error);
        Check(TorsoUp(target) <= .75f, "KO is holding a standing pose: " + name);
        float heldFloor = SkinMinimum(target);
        if (downEndpoint)
            Check(Mathf.Abs(heldFloor - beforeFloor) < .001f, "KO changed the calibrated floor contact.");
        else Check(heldFloor >= -.035f, "Fallback after a standing endpoint sank below the floor.");
        Vector3 heldHips = target.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
        target.HoldServerDownPose();
        Check(Vector3.Distance(target.Animator.GetBoneTransform(HumanBodyBones.Hips).position, heldHips) < .001f,
            "Repeated KO moved the held pose.");
        target.Animator.transform.position += Vector3.down * 2;
        typeof(CharacterCombat).GetMethod("LateUpdate", Private).Invoke(target, null);
        Check(Mathf.Abs(SkinMinimum(target) - heldFloor) < .001f, "Held pose drifted after a root write.");
        fixture.Render(name + "-" + originalReceiver.name);
        target.ClearServerDownPose();
        target.ResetCombat();
        Check(!target.IsDead && !target.IsServerDownPoseHeld && !target.HasServerDownPose &&
            target.Animator.enabled && target.Animator.speed == 1, "Revive did not release the pose.");
        return new JObject {
            ["receiver"] = originalReceiver.name, ["move"] = name,
            ["usedFallback"] = !downEndpoint,
            ["maxBoneError"] = downEndpoint ? error : 0, ["sourceFloor"] = beforeFloor, ["heldFloor"] = heldFloor
        };
    }

    private static JObject ValidateFallback(CharacterCombat original)
    {
        using var fixture = new PoseFixture(original, original);
        var target = fixture.Target;
        target.Animator.transform.position = Vector3.zero;
        target.HoldServerDownPose();
        Check(target.IsServerDownPoseHeld && target.HasServerDownPose, "Snapshot fallback failed: " + original.name);
        Check(TorsoUp(target) <= .75f, "Snapshot KO fallback is standing.");
        float floor = SkinMinimum(target);
        Check(floor >= -.035f, "Calibrated fallback is below the floor: " + original.name + " y=" + floor);
        fixture.Source.gameObject.SetActive(false);
        fixture.Render("Fallback-" + original.name);
        target.ResetCombat();
        target.ClearServerDownPose();
        Check(target.Animator.enabled && !target.IsDead && !target.HasServerDownPose,
            "Next-match reset did not clear the down pose.");
        return new JObject { ["receiver"] = original.name, ["move"] = "snapshot fallback", ["heldFloor"] = floor };
    }

    private static float TorsoUp(CharacterCombat fighter)
    {
        var hips = fighter.Animator.GetBoneTransform(HumanBodyBones.Hips);
        var chest = fighter.Animator.GetBoneTransform(HumanBodyBones.UpperChest) ??
            fighter.Animator.GetBoneTransform(HumanBodyBones.Chest) ??
            fighter.Animator.GetBoneTransform(HumanBodyBones.Spine);
        return Mathf.Abs(Vector3.Dot((chest.position - hips.position).normalized, Vector3.up));
    }
}
