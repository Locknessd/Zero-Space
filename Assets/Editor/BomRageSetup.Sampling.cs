using System;
using System.Linq;
using System.Reflection;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        sealed class Preview : IDisposable
        {
            readonly Scene active = SceneManager.GetActiveScene();
            readonly PropertyInfo[] singletons = new[] { typeof(GameManager), typeof(MemeBattleUI),
                typeof(WebSocketManager), typeof(MortalKombatCamera), typeof(CombatPositioningController) }
                .Select(t => t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)).ToArray();
            readonly object[] originals;
            Scene scene;
            public CharacterCombat[] Fighters { get; private set; }

            public Preview()
            {
                originals = singletons.Select(p => p.GetValue(null)).ToArray();
                try
                {
                    scene = EditorSceneManager.OpenPreviewScene(ScenePath);
                    var all = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<CharacterCombat>(true));
                    Fighters = new[] { "Mankey", "Pepe" }.Select(n => all.Single(f => f.name == n)).ToArray();
                    foreach (var fighter in Fighters)
                    {
                        fighter.battleSfx = null;
                        fighter.battleVfx = null;
                        fighter.hitEffect = null;
                    }
                    singletons.Last().SetValue(null, null);
                }
                catch
                {
                    Dispose();
                    throw;
                }
            }

            public void Dispose()
            {
                try
                {
                    if (Fighters != null)
                        foreach (var fighter in Fighters)
                            if (fighter) fighter.SourcePlayback?.Cancel();
                    if (scene.IsValid()) EditorSceneManager.ClosePreviewScene(scene);
                }
                finally
                {
                    for (int i = 0; i < singletons.Length; i++) singletons[i].SetValue(null, originals[i]);
                    if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
                }
            }
        }

        sealed class Measurement
        {
            public float Seconds;
            public float Gap = float.MaxValue;
            public HumanBodyBones Limb;
            public Vector3 Offset;
            public Vector3 Direction;
        }

        static Measurement Measure(Preview preview, CharacterCombat source, CharacterCombat target, CombatTripletData move)
        {
            PositionPair(source, target, move);
            if (!source.ExecuteAttack(move, target, false) || source.SourcePlayback == null)
                throw new InvalidOperationException("Could not sample " + move.moveName + "/" + source.name);
            var pair = source.SourcePlayback;
            try
            {
                var result = new Measurement();
                var hips = target.Animator.GetBoneTransform(HumanBodyBones.Hips);
                foreach (var limb in new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot })
                {
                    var foot = source.Animator.GetBoneTransform(limb);
                    for (float seconds = .2f; seconds < pair.Duration - .2f; seconds += 1f / 120)
                    {
                        pair.EvaluateAt(seconds);
                        float distance = Vector3.Distance(foot.position, hips.position);
                        if (distance >= result.Gap) continue;
                        result.Gap = distance;
                        result.Seconds = seconds;
                        result.Limb = limb;
                        result.Offset = hips.InverseTransformPoint(foot.position);
                    }
                }
                var selected = source.Animator.GetBoneTransform(result.Limb);
                pair.EvaluateAt(result.Seconds - 1f / 120);
                Vector3 before = selected.position;
                pair.EvaluateAt(result.Seconds + 1f / 120);
                result.Direction = target.Animator.transform.InverseTransformDirection(selected.position - before).normalized;
                if (result.Direction.sqrMagnitude < .5f) result.Direction = Vector3.forward;
                if (!float.IsFinite(result.Gap) || result.Gap > .8f)
                    throw new InvalidOperationException("KickGroin pair cannot reach the victim: " + result.Gap);
                return result;
            }
            finally
            {
                pair.Cancel();
            }
        }

        static void PositionPair(CharacterCombat source, CharacterCombat target, CombatTripletData move)
        {
            float direction = source.name == "Mankey" ? 1 : -1;
            var rotation = Quaternion.LookRotation(Vector3.right * direction);
            var position = Vector3.left * move.attackRange * .5f * direction;
            source.Animator.transform.SetPositionAndRotation(position, rotation);
            target.Animator.transform.SetPositionAndRotation(position + rotation * move.sourcePair.receiverOffset,
                rotation * move.sourcePair.receiverRotation);
        }

        static CombatActionDefinition KickDefinition(CombatTripletData move, Measurement measured, Avatar victim)
        {
            var definition = ScriptableObject.CreateInstance<CombatActionDefinition>();
            definition.actionId = move.moveName;
            definition.motionEndSeconds = move.moveName == "KickGroin_Sequence1" ? 1.9f : 2f;
            definition.displayName = move.moveName.Replace('_', ' ');
            definition.gameplayTrigger = "RAGE ordinary ATTACK, slot:null; one authored contact. Server owns damage.";
            definition.entryAndInterruption = "Existing unarmed Humanoid pair playback and cancellation.";
            definition.recovery = "End both roles after the kick follow-through, without the conversation tail. " +
                "Use existing 0.3s living standing recovery and server KO hold; source clips remain unchanged.";
            definition.presentation = "Contact sampled from foot/hip proximity at 120Hz; skin polish requires visual review.";
            definition.contacts = new[] { new CombatActionDefinition.Contact
            {
                strikeId = move.moveName + "/01", attack = move.attackAnim, reaction = move.hitAnim,
                seconds = measured.Seconds,
                activeWindowSeconds = new Vector2(measured.Seconds - 1f / 120, measured.Seconds + 1f / 120),
                strikingLimb = measured.Limb, targetRegion = "Lower torso",
                directionInVictimSpace = measured.Direction,
                presentationGroup = "light_hit",
                continuation = "Native paired continuation; apply only the accepted server damage."
            } };
            definition.presentationProfile = new BattleSfxBank.Move
            {
                label = move.moveName, attack = move.attackAnim, reaction = move.hitAnim,
                cues = new[]
                {
                    new BattleSfxBank.Cue { seconds = Mathf.Max(0, measured.Seconds - .1f), group = "light_swing" },
                    new BattleSfxBank.Cue
                    {
                        seconds = measured.Seconds, group = "light_hit", hasContactPoint = true,
                        contactBone = HumanBodyBones.Hips, contactOffset = measured.Offset,
                        contactSource = measured.Limb.ToString(),
                        avatarContacts = new[] { new BattleSfxBank.ContactAnchor
                        { avatar = victim, bone = HumanBodyBones.Hips, offset = measured.Offset } }
                    }
                }
            };
            return definition;
        }
    }
}
