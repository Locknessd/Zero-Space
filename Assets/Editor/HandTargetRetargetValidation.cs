using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Checks stroke math, a real imported Avatar, IK callbacks, blending and relay cleanup offline.</summary>
public static class HandTargetRetargetValidation
{
    const string ReportPath = "Logs/HandTargetRetargetValidation.txt";
    static readonly MethodInfo Advance = typeof(HandTargetRetargetController).GetMethod(
        "AdvanceMotion", BindingFlags.Instance | BindingFlags.NonPublic);
    static StringBuilder report;

    [MenuItem("Tools/Animation/Hand Target/Validate Offline")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run offline validation outside Play Mode.");
        report = new StringBuilder();
        report.AppendLine("Unity " + Application.unityVersion + " / offline native IK / UTC " +
            DateTime.UtcNow.ToString("O"));
        var errors = new List<string>();
        Application.LogCallback listener = (message, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
                errors.Add(message);
        };
        var scene = EditorSceneManager.NewPreviewScene();
        AnimatorController controller = null;
        string before = Hash(HandTargetRetargetSetup.ClipPath);
        Application.logMessageReceived += listener;
        try
        {
            CheckStrokeMath(scene);
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(HandTargetRetargetSetup.ClipPath);
            Check(clip && clip.humanMotion, "PairATest is a real Humanoid clip");
            controller = HandTargetRetargetSetup.CreateController(clip);
            Check(controller.layers[0].iKPass, "Test controller enables IK Pass");
            var hand = HandTargetRetargetSetup.CreateActor(scene, controller);
            Check(hand.animator.avatar.isHuman && hand.animator.avatar.isValid, "Imported Avatar is valid");
            HandTargetRetargetSetup.CreateGripPreset(hand);
            Check(hand.gripPose.Length == 15, "Grip preset contains the 15 right finger joints");
            CheckGripWhitelist();
            CheckCallbacks(hand);
            Check(Hash(HandTargetRetargetSetup.ClipPath) == before, "Source PairATest bytes remain unchanged");
            Check(errors.Count == 0, "No Unity errors or exceptions: " + string.Join("; ", errors));
            report.AppendLine("PASS: all offline checks passed.");
            report.AppendLine("PENDING: user review of hand orientation, reach, grip and moving pelvis in Play Mode.");
        }
        catch (Exception exception)
        {
            report.AppendLine("FAIL: " + exception);
            throw;
        }
        finally
        {
            Application.logMessageReceived -= listener;
            EditorSceneManager.ClosePreviewScene(scene);
            if (controller)
            {
                foreach (var layer in controller.layers)
                {
                    foreach (var state in layer.stateMachine.states)
                        UnityEngine.Object.DestroyImmediate(state.state);
                    UnityEngine.Object.DestroyImmediate(layer.stateMachine);
                }
                UnityEngine.Object.DestroyImmediate(controller);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report.ToString());
            Debug.Log("[HandTarget validation] " + report);
        }
    }

    static void CheckStrokeMath(UnityEngine.SceneManagement.Scene scene)
    {
        var easing = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        Check(Near(HandTargetStroke.Offset(0f, -0.04f, 0.04f, easing), -0.04f), "Stroke starts at minimum");
        Check(Near(HandTargetStroke.Offset(0.5f, -0.04f, 0.04f, easing), 0.04f), "Half-cycle reaches maximum");
        Check(Near(HandTargetStroke.Offset(1f, -0.04f, 0.04f, easing), -0.04f), "Full cycle returns to minimum");
        float maximumStep = 0f;
        float previous = HandTargetStroke.Offset(0f, -0.04f, 0.04f, easing);
        for (int i = 1; i <= 1200; i++)
        {
            float value = HandTargetStroke.Offset(i / 600f, -0.04f, 0.04f, easing);
            if (value < -0.04001f || value > 0.04001f)
                throw new InvalidOperationException("Stroke escaped its endpoints.");
            maximumStep = Mathf.Max(maximumStep, Mathf.Abs(value - previous));
            previous = value;
        }
        Check(maximumStep < 0.0005f, "Two cycles remain bounded and continuous");
        Check(Mathf.Abs(HandTargetStroke.Offset(0.0001f, 0f, 1f, easing)) < 0.000001f,
            "Default easing decelerates to zero speed at the reversal");
        var anchor = new GameObject("Math anchor").transform;
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(anchor.gameObject, scene);
        anchor.SetPositionAndRotation(new Vector3(3f, 2f, -1f), Quaternion.Euler(30f, 60f, 10f));
        Vector3 expected = anchor.position + anchor.up * 0.2f;
        Check(Vector3.Distance(HandTargetStroke.WorldPosition(anchor, 0.2f), expected) < 0.0001f,
            "Stroke follows rotated anchor local Y");
        var offset = new Vector3(20f, 30f, 40f);
        Quaternion rotation = HandTargetStroke.WorldRotation(anchor, offset, 0.25f, 5f);
        Quaternion expectedRotation = anchor.rotation * Quaternion.Euler(5f, 0f, 0f) * Quaternion.Euler(offset);
        Check(Quaternion.Angle(rotation, expectedRotation) < 0.01f, "Wrist flex follows the stroke phase");
    }

    static void CheckGripWhitelist()
    {
        Check(!HandTargetRetargetController.IsRightFinger(HumanBodyBones.RightHand), "Grip excludes wrist");
        Check(!HandTargetRetargetController.IsRightFinger(HumanBodyBones.LeftIndexProximal),
            "Grip excludes the other hand");
        Check(!HandTargetRetargetController.IsRightFinger(HumanBodyBones.Hips), "Grip excludes body bones");
    }

    static void Tick(HandTargetRetargetController hand, float delta)
    {
        Advance.Invoke(hand, new object[] { delta });
        hand.animator.Update(delta);
    }

    static void CheckCallbacks(HandTargetRetargetController hand)
    {
        hand.blendSmoothTime = 0f;
        for (int i = 0; i < 120; i++)
            Tick(hand, 1f / 60f);
        Check(hand.IKCallbackCount > 0, "Real Animator.Update invokes the child Animator IK relay");
        Check(hand.LastAppliedWeight > 0.99f, "Test clip receives the requested IK weight");
        Vector3 local = hand.pelvisAnchor.InverseTransformPoint(hand.TargetPosition);
        Check(Mathf.Abs(local.x) < 0.0001f && Mathf.Abs(local.z) < 0.0001f,
            "Target remains on the local Y axis");
        Check(local.y >= hand.minStrokeOffset - 0.0001f && local.y <= hand.maxStrokeOffset + 0.0001f,
            "Smoothed target remains inside the stroke endpoints");
        float distance = Vector3.Distance(hand.animator.GetBoneTransform(HumanBodyBones.RightHand).position,
            hand.TargetPosition);
        report.AppendLine("MEASURED offline IK wrist-to-target distance=" + distance.ToString("F5") + " m");
        Check(distance < 0.05f, "Humanoid solver reaches the configured preview target");
        float maxFingerError = 0f;
        foreach (var finger in hand.gripPose)
        {
            var joint = hand.animator.GetBoneTransform(finger.bone);
            maxFingerError = Mathf.Max(maxFingerError, Quaternion.Angle(joint.localRotation, finger.localRotation));
        }
        report.AppendLine("MEASURED offline maximum grip joint error=" + maxFingerError.ToString("F4") + " degrees");
        Check(maxFingerError < 0.5f, "Actual finger rotations match the authored grip");
        hand.blendWeight = 0f;
        Tick(hand, 1f / 60f);
        Check(hand.LastAppliedWeight == 0f, "Zero blend returns control to the base clip");
        Vector3 hips = hand.animator.GetBoneTransform(HumanBodyBones.Hips).position;
        Vector3 otherHand = hand.animator.GetBoneTransform(HumanBodyBones.LeftHand).position;
        hand.blendWeight = 1f;
        Advance.Invoke(hand, new object[] { 1f / 60f });
        hand.animator.Update(0f);
        Check(Vector3.Distance(hips, hand.animator.GetBoneTransform(HumanBodyBones.Hips).position) < 0.001f,
            "Right-hand override preserves the hips at the same base-animation time");
        Check(Vector3.Distance(otherHand, hand.animator.GetBoneTransform(HumanBodyBones.LeftHand).position) < 0.001f,
            "Right-hand override preserves the other hand at the same base-animation time");
        var unrelated = new AnimationClip { name = "Not the base clip" };
        hand.baseClipFilter = unrelated;
        Tick(hand, 1f / 60f);
        Check(hand.LastAppliedWeight == 0f, "Another clip does not activate the override");
        UnityEngine.Object.DestroyImmediate(unrelated);
        hand.baseClipFilter = null;
        Tick(hand, 1f / 60f);
        Check(hand.LastAppliedWeight > 0.99f, "Unfiltered mode supports externally evaluated clips");
        int count = hand.IKCallbackCount;
        hand.ikLayerIndex = 1;
        Tick(hand, 1f / 60f);
        Check(hand.IKCallbackCount == count, "Other IK layers do not advance the controller");
        hand.ikLayerIndex = 0;
        hand.blendSmoothTime = 0.15f;
        hand.ResetMotion();
        Tick(hand, 0f);
        Check(float.IsFinite(hand.CurrentBlend), "Paused delta does not produce NaN");
        for (int i = 0; i < 60; i++)
            Tick(hand, 1f / 60f);
        Check(hand.CurrentBlend > 0.99f, "Blend converges smoothly to one");
        hand.enabled = false;
        hand.animator.Update(1f / 60f);
        hand.enabled = true;
        Check(hand.RebindAnimator(), "Controller can be rebound after disable/enable");
        Check(hand.animator.GetComponents<HandTargetAnimatorIKRelay>().Length == 1,
            "Rebinding reuses a single relay");
        for (int i = 0; i < 2; i++)
            Tick(hand, 1f / 60f);
        Check(hand.IKCallbackCount > 0, "IK callbacks resume after rebinding");
        hand.pelvisAnchor = null;
        Tick(hand, 1f / 60f);
        Check(hand.LastAppliedWeight == 0f, "Missing anchor safely restores the base pose");
    }

    static bool Near(float a, float b) => Mathf.Abs(a - b) < 0.00001f;

    static void Check(bool success, string message)
    {
        report.AppendLine((success ? "PASS: " : "FAIL: ") + message);
        if (!success)
            throw new InvalidOperationException(message);
    }

    static string Hash(string path)
    {
        using (var algorithm = SHA256.Create())
            return Convert.ToBase64String(algorithm.ComputeHash(File.ReadAllBytes(path)));
    }
}
