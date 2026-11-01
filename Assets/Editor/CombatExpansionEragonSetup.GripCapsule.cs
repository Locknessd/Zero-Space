using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        const string CapsuleGripName = "EragonCapsuleGrip";
        const float CapsuleDiameter = .14f;
        const float CapsuleSizeScale = .85f;

        static string GripCapsulePath(string fighter) => RepeatFolder + "/" + fighter + "_GripCapsule.prefab";

        static string GripSocket(FrankTestDriver driver)
        {
            string boneName = driver.pose.sourceHumanAvatar.humanDescription.human
                .Single(bone => bone.humanName == "RightHand").boneName;
            var hand = driver.GetComponentsInChildren<Transform>(true).Single(bone => bone.name == boneName);
            return AnimationUtility.CalculateTransformPath(hand, driver.pose.driver.transform);
        }

        static void PrepareGripCapsules()
        {
            var properties = new[] { typeof(GameManager), typeof(MemeBattleUI), typeof(WebSocketManager),
                typeof(MortalKombatCamera), typeof(CombatPositioningController) }
                .Select(type => type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)).ToArray();
            var values = properties.Select(property => property.GetValue(null)).ToArray();
            var scene = EditorSceneManager.OpenPreviewScene(CombatExpansionInventory.Battle);
            var report = new StringBuilder("Eragon right-hand capsule authoring.\n");
            try
            {
                foreach (var property in properties)
                    property.SetValue(null, null);
                var game = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
                var fighters = new[] { game.leftCombat, game.rightCombat };
                var material = CapsuleMaterial();
                foreach (var fighter in fighters)
                {
                    fighter.battleSfx = null;
                    fighter.battleVfx = null;
                    fighter.hitEffect = null;
                    if (!fighter.Initialize())
                        throw new InvalidOperationException("Cannot initialize capsule calibration fighter.");
                }
                foreach (var source in fighters)
                {
                    foreach (var fighter in fighters)
                        fighter.ResetCombat();
                    var target = fighters.Single(fighter => fighter != source);
                    var move = MakeMove(source, target);
                    move.sourcePair.showWeapon = false;
                    move.sourcePair.attackerWeaponPrefab = null;
                    source.transform.position = Vector3.zero;
                    target.transform.position = Vector3.right * Range;
                    if (!source.ExecuteAttack(move, target))
                        throw new InvalidOperationException("Cannot calibrate Eragon capsule on " + source.name);
                    var playback = source.SourcePlayback;
                    try
                    {
                        playback.EvaluateAt(ContactSeconds);
                        var limb = playback.AttackerActor.Pose.limbs.Single(candidate =>
                            candidate.end == source.Animator.GetBoneTransform(HumanBodyBones.RightHand));
                        var chest = target.Animator.GetBoneTransform(HumanBodyBones.Chest);
                        var end = chest.position - playback.AttackerActor.transform.forward * .18f;
                        Vector3 direction = (end - limb.SourceGrip).normalized;
                        float length = Mathf.Clamp(Vector3.Distance(end, limb.SourceGrip) + .08f, .65f, 1.25f);
                        SaveGripCapsule(source.name, limb.sourceEnd, limb.SourceGrip, direction, length, material);
                        report.AppendLine(source.name + " socket=" + GripSocket(move.sourcePair.attackerDriver) +
                            $"; length={length * CapsuleSizeScale:F3}m; " +
                            $"diameter={CapsuleDiameter * CapsuleSizeScale:F3}m");
                    }
                    finally
                    {
                        playback.Cancel();
                    }
                }
                Directory.CreateDirectory(Output);
                File.WriteAllText(Output + "/GripCapsule.txt", report.ToString());
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                for (int index = 0; index < properties.Length; index++)
                    properties[index].SetValue(null, values[index]);
            }
        }

        static Material CapsuleMaterial()
        {
            string path = RepeatFolder + "/GripCapsuleBlue.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material)
                return material;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (!shader)
                throw new InvalidOperationException("Missing URP Lit shader for the grip capsule.");
            material = new Material(shader) { name = "Eragon Grip Capsule Blue" };
            material.SetColor("_BaseColor", new Color(.12f, .5f, .85f));
            material.SetFloat("_Smoothness", .25f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void SaveGripCapsule(string fighter, Transform hand, Vector3 grip,
            Vector3 direction, float length, Material material)
        {
            var root = new GameObject(fighter + "_GripCapsule");
            try
            {
                var marker = new GameObject(CapsuleGripName);
                marker.transform.SetParent(root.transform, false);
                marker.transform.localPosition = hand.InverseTransformPoint(grip);
                Vector3 start = hand.InverseTransformPoint(grip - direction * .08f);
                Vector3 end = hand.InverseTransformPoint(grip + direction * (length - .08f));
                Vector3 axis = end - start;
                var mesh = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                mesh.name = "Grip Capsule";
                mesh.transform.SetParent(root.transform, false);
                mesh.transform.localPosition = Vector3.Lerp(marker.transform.localPosition,
                    (start + end) * .5f, CapsuleSizeScale);
                mesh.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis.normalized);
                float width = CapsuleDiameter / Mathf.Abs(hand.lossyScale.x);
                mesh.transform.localScale = new Vector3(width, axis.magnitude * .5f, width) * CapsuleSizeScale;
                mesh.GetComponent<Renderer>().sharedMaterial = material;
                UnityEngine.Object.DestroyImmediate(mesh.GetComponent<Collider>());
                var tip = new GameObject(FrankTestActor.WeaponTipName);
                tip.transform.SetParent(root.transform, false);
                tip.transform.localPosition = mesh.transform.localPosition +
                    mesh.transform.localRotation * Vector3.up * mesh.transform.localScale.y;
                tip.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, axis.normalized);
                PrefabUtility.SaveAsPrefabAsset(root, GripCapsulePath(fighter));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        internal static void RequireGripCapsule(FrankBattlePairPlayback playback)
        {
            var pose = playback.AttackerActor.Pose;
            var renderers = pose.weaponRenderers.Where(renderer =>
                renderer && renderer.enabled && renderer.gameObject.activeInHierarchy).ToArray();
            if (renderers.Length != 1 || !renderers[0] || !renderers[0].enabled)
                throw new InvalidOperationException("Eragon must display one attacker capsule.");
            var root = renderers[0].transform.parent;
            var grip = root.Find(CapsuleGripName);
            var hand = pose.driver.transform.Find(playback.Move.sourcePair.attackerWeaponSocket);
            var limb = pose.limbs.Single(candidate =>
                candidate.end == playback.AttackerActor.character.GetBoneTransform(HumanBodyBones.RightHand));
            if (!grip || root.parent != hand || Vector3.Distance(grip.position, limb.TargetGrip) > .16f)
                throw new InvalidOperationException("Eragon capsule is detached from the right-hand grip.");
            if (root.GetComponentsInChildren<Collider>(true).Any(collider => collider.enabled) ||
                playback.ReceiverActor.Pose.weaponRenderers.Any(renderer => renderer && renderer.enabled))
                throw new InvalidOperationException("The capsule must be visual-only and attacker-only.");
        }
    }
}
