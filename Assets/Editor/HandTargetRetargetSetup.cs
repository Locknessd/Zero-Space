using System;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Creates a separate, offline authoring scene. Never edits battle scenes or the source clip.</summary>
public static class HandTargetRetargetSetup
{
    public const string ClipPath = "Assets/MoCapCentral/MC_GreetTalk/Animations/Greet/" +
        "MCU_am_StandConv_Greet_01_ShakeHands_PairATest.anim";
    public const string ModelPath = "Assets/MoCapCentral/MC_GreetTalk/Characters/MCUnity/Prefab/rig_MCUnity.prefab";
    public const string OutputFolder = "Assets/AnimationShowcase/HandTargetRetarget";

    [MenuItem("Tools/Animation/Hand Target/Create PairA Test Scene")]
    public static void CreateTestAssets()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Create the hand target scene outside Play Mode.");
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        if (!clip || !clip.humanMotion)
            throw new InvalidOperationException("PairATest must be an imported Humanoid animation clip.");
        EnsureFolder(OutputFolder);
        string controllerPath = AssetDatabase.GenerateUniqueAssetPath(OutputFolder + "/PairATest.controller");
        var controller = CreateController(clip, controllerPath);
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        string scenePath = AssetDatabase.GenerateUniqueAssetPath(OutputFolder + "/HandTargetPairATest.unity");
        try
        {
            SceneManager.SetActiveScene(scene);
            HandTargetRetargetController hand = CreateActor(scene, controller);
            CreateGripPreset(hand);
            CreatePresentation(scene, hand.animator);
            if (!EditorSceneManager.SaveScene(scene, scenePath))
                throw new IOException("Could not save the hand target test scene.");
            AssetDatabase.SaveAssetIfDirty(controller);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
        var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(scenePath);
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
        Debug.Log("[HandTarget] Created " + scenePath + ". Open it on its own and press Play. " +
            "The PairATest clip remains the unmodified base animation.");
    }

    public static AnimatorController CreateController(AnimationClip clip, string assetPath = null)
    {
        AnimatorController controller;
        if (string.IsNullOrEmpty(assetPath))
        {
            controller = new AnimatorController { name = "HandTarget offline test" };
            controller.AddLayer("Base Layer");
        }
        else
        {
            controller = AnimatorController.CreateAnimatorControllerAtPath(assetPath);
        }
        var layers = controller.layers;
        layers[0].iKPass = true;
        controller.layers = layers;
        var machine = layers[0].stateMachine;
        var state = machine.AddState("PairATest");
        state.motion = clip;
        state.iKOnFeet = false;
        machine.defaultState = state;
        return controller;
    }

    public static HandTargetRetargetController CreateActor(Scene scene, RuntimeAnimatorController controller)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (!prefab)
            throw new InvalidOperationException("The imported MCUnity preview model is missing.");
        var root = new GameObject("Hand Target PairA Test");
        SceneManager.MoveGameObjectToScene(root, scene);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        model.transform.SetParent(root.transform, false);
        var animator = model.GetComponentInChildren<Animator>(true);
        if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
            throw new InvalidOperationException("The MCUnity model needs its valid Humanoid Avatar.");
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.Rebind();
        animator.Update(0f);
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        var anchor = new GameObject("Pelvis Anchor (local Y is stroke axis)").transform;
        anchor.SetParent(hips, false);
        anchor.position = hips.position - root.transform.up * 0.08f + root.transform.forward * 0.16f;
        // Local +Y points forward; local +Z points downward. User can rotate this anchor freely.
        anchor.rotation = Quaternion.LookRotation(-root.transform.up, root.transform.forward);
        var hand = root.AddComponent<HandTargetRetargetController>();
        hand.animator = animator;
        hand.pelvisAnchor = anchor;
        hand.baseClipFilter = AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath);
        AlignPalmToAnchor(hand);
        hand.RebindAnimator();
        return hand;
    }

    public static void AlignPalmToAnchor(HandTargetRetargetController controller)
    {
        var animator = controller.animator;
        Transform wrist = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Transform middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
        Transform index = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
        Transform little = animator.GetBoneTransform(HumanBodyBones.RightLittleProximal);
        if (!wrist || !middle || !index || !little || !controller.pelvisAnchor)
            return;
        Vector3 fingers = wrist.InverseTransformDirection(middle.position - wrist.position).normalized;
        Vector3 acrossPalm = wrist.InverseTransformDirection(index.position - little.position).normalized;
        Vector3 palmNormal = Vector3.Cross(fingers, acrossPalm).normalized;
        if (fingers.sqrMagnitude < 0.5f || palmNormal.sqrMagnitude < 0.5f)
            return;
        Quaternion boneBasis = Quaternion.LookRotation(fingers, palmNormal);
        Transform anchor = controller.pelvisAnchor;
        // Finger direction follows local +Y; the right palm faces local +Z (down in the test scene).
        Quaternion desiredBasis = Quaternion.LookRotation(anchor.up, anchor.forward);
        Quaternion handWorld = desiredBasis * Quaternion.Inverse(boneBasis);
        controller.handRotationOffset = (Quaternion.Inverse(anchor.rotation) * handWorld).eulerAngles;
    }

    [MenuItem("CONTEXT/HandTargetRetargetController/Create Humanoid Grip Preset")]
    static void CreateGripPresetMenu(MenuCommand command)
    {
        var hand = (HandTargetRetargetController)command.context;
        Undo.RecordObject(hand, "Create right hand grip preset");
        CreateGripPreset(hand);
        EditorUtility.SetDirty(hand);
    }

    public static void CreateGripPreset(HandTargetRetargetController hand)
    {
        var animator = hand.animator;
        if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
            throw new InvalidOperationException("Assign a valid Humanoid Animator before creating the grip.");
        using (var handler = new HumanPoseHandler(animator.avatar, animator.transform))
        {
            var original = new HumanPose();
            handler.GetHumanPose(ref original);
            var grip = original;
            grip.muscles = (float[])original.muscles.Clone();
            try
            {
                string[] names = HumanTrait.MuscleName;
                for (int i = 0; i < names.Length; i++)
                {
                    int bone = HumanTrait.BoneFromMuscle(i);
                    if (bone < 0 || !HandTargetRetargetController.IsRightFinger((HumanBodyBones)bone))
                        continue;
                    // Avatar muscle mapping avoids guessing each model's finger rotation axes.
                    if (names[i].Contains("Stretched"))
                        grip.muscles[i] = names[i].Contains("Thumb") ? -0.1f : -0.55f;
                    else if (names[i].Contains("Spread"))
                        grip.muscles[i] = 0f;
                }
                handler.SetHumanPose(ref grip);
                hand.CaptureGripPose();
            }
            finally
            {
                handler.SetHumanPose(ref original);
            }
        }
    }

    static void CreatePresentation(Scene scene, Animator animator)
    {
        Vector3 center = animator.GetBoneTransform(HumanBodyBones.Hips).position;
        var camera = new GameObject("Preview Camera").AddComponent<Camera>();
        SceneManager.MoveGameObjectToScene(camera.gameObject, scene);
        camera.tag = "MainCamera";
        camera.transform.position = center + new Vector3(2.4f, 0.5f, 2.4f);
        camera.transform.LookAt(center);
        camera.fieldOfView = 40f;
        camera.backgroundColor = new Color(0.12f, 0.14f, 0.18f);
        camera.clearFlags = CameraClearFlags.SolidColor;
        var light = new GameObject("Preview Light").AddComponent<Light>();
        SceneManager.MoveGameObjectToScene(light.gameObject, scene);
        light.type = LightType.Directional;
        light.intensity = 1.3f;
        light.transform.rotation = Quaternion.Euler(35f, -35f, 0f);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader)
            return;
        var material = new Material(shader) { name = "Hand Target Preview" };
        material.color = new Color(0.65f, 0.72f, 0.8f);
        string path = AssetDatabase.GenerateUniqueAssetPath(OutputFolder + "/Preview.mat");
        AssetDatabase.CreateAsset(material, path);
        foreach (var renderer in animator.GetComponentsInChildren<Renderer>(true))
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
                materials[i] = material;
            renderer.sharedMaterials = materials;
        }
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
