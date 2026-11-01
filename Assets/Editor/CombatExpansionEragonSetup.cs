using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        public const string ActionId = "Heavy_Eragon_Standing";
        public const int RepeatCount = 5;
        const string Clips = "Assets/Selected/Rough Pack Demo/";
        const string Actions = "Assets/CombatExpansion/Actions/";
        const string Output = "GeneratedAssets/CombatExpansion/EragonStanding";
        const float Range = 1f;
        const float ContactSeconds = .25f;

        static AnimationClip Clip(string role)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(Clips + "Eragon_Standing_" + role + ".anim");
            if (!clip || !clip.humanMotion)
                throw new InvalidOperationException("Missing humanoid Eragon " + role + " clip.");
            return clip;
        }

        static CombatTripletData MakeMove(CharacterCombat source, CharacterCombat target)
        {
            var attack = Clip("Attack");
            var reaction = Clip("Hit");
            var attackDriver = source.lightCombatMoves.First(m => m.sourcePair?.unarmedIndex >= 0)
                .sourcePair.attackerDriver;
            var reactionDriver = target.lightCombatMoves.First(m => m.sourcePair?.unarmedIndex >= 0)
                .sourcePair.attackerDriver;
            return new CombatTripletData
            {
                moveName = ActionId,
                attackAnim = attack,
                hitAnim = reaction,
                attackRange = Range,
                sourcePair = new FrankBattlePair
                {
                    attack = attack,
                    reaction = reaction,
                    attacks = AssetDatabase.LoadAssetAtPath<FrankAttackTrack>(AttackTrackPath),
                    reactions = AssetDatabase.LoadAssetAtPath<FrankReactionTrack>(ReactionTrackPath),
                    attackerDriver = attackDriver,
                    receiverDriver = reactionDriver,
                    receiverOffset = Vector3.forward * Range,
                    receiverRotation = Quaternion.identity,
                    entryBlendSeconds = .08f,
                    showWeapon = true,
                    attackerWeaponPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(GripCapsulePath(source.name)),
                    attackerWeaponSocket = GripSocket(attackDriver),
                    maximumAlignmentError = .15f,
                    standingRecoverySeconds = .2f,
                    standingRecoverySpacing = 1.6f,
                    transferReceiverFingers = true,
                    pepeAttacks = source.name == "Pepe"
                }
            };
        }

        [MenuItem("Tools/Battle/Combat Expansion/Install Eragon standing heavy pair")]
        public static void Install()
        {
            CombatExpansionHumanoidStudy.RequireEditor();
            var scene = SceneManager.GetSceneByPath(CombatExpansionInventory.Battle);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open BattleScene before installing the Eragon heavy pair.");
            var game = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
            var fighters = new[] { game.leftCombat, game.rightCombat };
            var bank = game.battleSfx ? game.battleSfx.bank : null;
            if (!bank || fighters.Any(f => !f || !f.Animator))
                throw new InvalidOperationException("The battle needs two configured fighters and its audio bank.");
            PrepareRepeatTracks();
            PrepareWhiteBlood();
            PrepareGripCapsules();
            foreach (string role in new[] { "Attack", "Hit" })
            {
                var clip = Clip(role);
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                Undo.RecordObject(clip, "Make Eragon combat clip play once");
                settings.loopTime = false;
                settings.loopBlend = false;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                EditorUtility.SetDirty(clip);
                AssetDatabase.SaveAssetIfDirty(clip);
            }
            Undo.RecordObjects(fighters.Cast<UnityEngine.Object>().ToArray(), "Add Eragon standing heavy pair");
            foreach (var source in fighters)
            {
                var target = fighters.Single(f => f != source);
                var move = MakeMove(source, target);
                var prepared = Definition(move);
                move.actionDefinition = prepared;
                string[] errors = prepared.Validate(move, bank).ToArray();
                if (errors.Length != 0)
                {
                    UnityEngine.Object.DestroyImmediate(prepared);
                    throw new InvalidOperationException(string.Join("\n", errors));
                }
                string path = Actions + ActionId + "_" + source.name + ".asset";
                var saved = AssetDatabase.LoadAssetAtPath<CombatActionDefinition>(path);
                if (!saved)
                {
                    AssetDatabase.CreateAsset(prepared, path);
                    saved = prepared;
                }
                else
                {
                    Undo.RecordObject(saved, "Update Eragon standing heavy pair");
                    EditorUtility.CopySerialized(prepared, saved);
                    UnityEngine.Object.DestroyImmediate(prepared);
                    EditorUtility.SetDirty(saved);
                }
                AssetDatabase.SaveAssetIfDirty(saved);
                move.actionDefinition = saved;
                source.heavyCombatMoves = (source.heavyCombatMoves ?? Array.Empty<CombatTripletData>())
                    .Where(m => m == null || m.moveName != ActionId).Concat(new[] { move }).ToArray();
                EditorUtility.SetDirty(source);
            }
            CombatExpansionSceneActionSave.Save(scene, fighters, new[] { ActionId });
            Debug.Log("Installed " + ActionId + " in both heavy pools and the animation browser.");
        }

        static CombatActionDefinition Definition(CombatTripletData move)
        {
            var action = ScriptableObject.CreateInstance<CombatActionDefinition>();
            action.name = ActionId;
            action.actionId = ActionId;
            action.displayName = "Eragon Standing Heavy";
            action.gameplayTrigger = "Random heavy pool, exact animationId, EnqueueCombatAction and animation browser.";
            action.entryAndInterruption = "Humanoid pair with a capsule held in the attacker's right hand. " +
                "The existing shared source clock owns both actors. " +
                "Pair cancellation restores both actors and equipment.";
            action.recovery = "Repeat both source clips five times on one 2.5-second action clock, " +
                "then blend living fighters back to standing idle once.";
            action.presentation = "Each of five heavy contacts emits white blood from the capsule's WeaponTip, " +
                "with existing heavy impact audio. " +
                "The accepted server exchange owns damage.";
            action.presentationProfile = RepeatPresentation(move);
            action.contacts = RepeatContacts(move);
            return action;
        }
    }
}
