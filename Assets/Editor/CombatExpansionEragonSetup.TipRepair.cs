using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        [MenuItem("Tools/Battle/Combat Expansion/Repair missing Eragon weapon tips")]
        public static void RepairMissingWeaponTips()
        {
            CombatExpansionHumanoidStudy.RequireEditor();
            var stage = PrefabStageUtility.GetCurrentPrefabStage();
            foreach (string fighter in new[] { "Mankey", "Pepe" })
            {
                string path = GripCapsulePath(fighter);
                bool staged = stage != null && stage.assetPath == path;
                var root = staged ? stage.prefabContentsRoot : PrefabUtility.LoadPrefabContents(path);
                try
                {
                    if (root.transform.Find(FrankTestActor.WeaponTipName))
                        continue;
                    var capsule = root.transform.Find("Grip Capsule");
                    if (!capsule || !capsule.gameObject.activeInHierarchy)
                        throw new InvalidOperationException("Cannot locate the active Eragon capsule on " + fighter);
                    var tip = new GameObject(FrankTestActor.WeaponTipName);
                    if (staged)
                        Undo.RegisterCreatedObjectUndo(tip, "Restore Eragon weapon-tip emitter");
                    tip.transform.SetParent(root.transform, false);
                    tip.transform.SetPositionAndRotation(capsule.TransformPoint(Vector3.up),
                        Quaternion.LookRotation(capsule.up));
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                }
                finally
                {
                    if (!staged)
                        PrefabUtility.UnloadPrefabContents(root);
                }
            }
        }
    }
}
