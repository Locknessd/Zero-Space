using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        const string RepeatFolder = "Assets/CombatExpansion/EragonStanding";
        const string AttackTrackPath = RepeatFolder + "/AttackFiveCycles.asset";
        const string ReactionTrackPath = RepeatFolder + "/HitFiveCycles.asset";

        static void PrepareRepeatTracks()
        {
            var attack = Clip("Attack");
            var hit = Clip("Hit");
            if (Mathf.Abs(attack.length - hit.length) > .0001f)
                throw new InvalidOperationException("Eragon attack and hit cycles must have the same duration.");
            CombatExpansionHumanoidStudy.EnsureFolder(RepeatFolder);
            var attacks = ScriptableObject.CreateInstance<FrankAttackTrack>();
            attacks.steps = Enumerable.Range(0, RepeatCount).Select(index => new FrankAttackTrack.Step
            {
                stepId = ActionId + "/" + (index + 1).ToString("D2"),
                clip = attack,
                seconds = index * attack.length,
                sourceEndSeconds = attack.length,
                blendSeconds = 0
            }).ToArray();
            var reactions = ScriptableObject.CreateInstance<FrankReactionTrack>();
            reactions.segments = Enumerable.Range(0, RepeatCount).Select(index => new FrankReactionTrack.Segment
            {
                strikeId = ActionId + "/" + (index + 1).ToString("D2"),
                clip = hit,
                seconds = index * hit.length,
                blendSeconds = 0,
                terminal = index == RepeatCount - 1
            }).ToArray();
            bool attacksValid = attacks.TryValidate(out string attackError);
            bool reactionsValid = reactions.TryValidate(out string reactionError);
            if (!attacksValid || !reactionsValid)
            {
                UnityEngine.Object.DestroyImmediate(attacks);
                UnityEngine.Object.DestroyImmediate(reactions);
                throw new InvalidOperationException("Invalid Eragon repeat timeline: " + attackError + reactionError);
            }
            SaveTrack(AttackTrackPath, attacks);
            SaveTrack(ReactionTrackPath, reactions);
        }

        static void SaveTrack<T>(string path, T prepared) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadMainAssetAtPath(path);
            if (existing && !(existing is T))
                throw new InvalidOperationException("Unexpected asset at " + path);
            if (!existing)
            {
                AssetDatabase.CreateAsset(prepared, path);
                existing = prepared;
            }
            else
            {
                Undo.RecordObject(existing, "Update Eragon five-cycle timeline");
                EditorUtility.CopySerialized(prepared, existing);
                UnityEngine.Object.DestroyImmediate(prepared);
                EditorUtility.SetDirty(existing);
            }
            AssetDatabase.SaveAssetIfDirty(existing);
        }

        static BattleSfxBank.Move RepeatPresentation(CombatTripletData move)
        {
            return new BattleSfxBank.Move
            {
                label = ActionId,
                attack = move.attackAnim,
                reaction = move.hitAnim,
                cues = Enumerable.Range(0, RepeatCount).SelectMany(index => new[]
                {
                    new BattleSfxBank.Cue
                    {
                        seconds = index * move.attackAnim.length + .1f,
                        group = "heavy_swing"
                    },
                    new BattleSfxBank.Cue
                    {
                        seconds = index * move.attackAnim.length + ContactSeconds,
                        group = "heavy_hit",
                        hasContactPoint = true,
                        contactBone = HumanBodyBones.Chest,
                        contactSource = "RightHand",
                        impactPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(WhiteBloodPath),
                        impactAtWeaponTip = true
                    }
                }).ToArray()
            };
        }

        static CombatActionDefinition.Contact[] RepeatContacts(CombatTripletData move)
        {
            return Enumerable.Range(0, RepeatCount).Select(index =>
            {
                float seconds = index * move.attackAnim.length + ContactSeconds;
                return new CombatActionDefinition.Contact
                {
                    strikeId = ActionId + "/" + (index + 1).ToString("D2"),
                    attack = move.attackAnim,
                    reaction = move.hitAnim,
                    seconds = seconds,
                    activeWindowSeconds = new Vector2(seconds - 1f / 60, seconds + 1f / 60),
                    strikingLimb = HumanBodyBones.RightHand,
                    targetRegion = "Torso",
                    directionInVictimSpace = Vector3.forward,
                    result = CombatActionDefinition.Result.StandingRecoil,
                    presentationGroup = "heavy_hit",
                    continuation = "Continue this cycle on the shared five-cycle clock; " +
                        "the accepted server damage total is shared across all five contacts."
                };
            }).ToArray();
        }
    }
}
