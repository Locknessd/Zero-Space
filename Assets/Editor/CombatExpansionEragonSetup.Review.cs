using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        public static void Inspect()
        {
            Review(false);
        }

        public static void Validate()
        {
            Review(true);
        }

        static void Review(bool installed)
        {
            CombatExpansionHumanoidStudy.RequireEditor();
            Directory.CreateDirectory(Output);
            var properties = new[] { typeof(GameManager), typeof(MemeBattleUI), typeof(WebSocketManager),
                typeof(MortalKombatCamera), typeof(CombatPositioningController) }
                .Select(t => t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)).ToArray();
            var singletons = properties.Select(p => p.GetValue(null)).ToArray();
            var scene = EditorSceneManager.OpenPreviewScene(CombatExpansionInventory.Battle);
            var report = new StringBuilder();
            try
            {
                foreach (var property in properties)
                    property.SetValue(null, null);
                var game = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
                var fighters = new[] { game.leftCombat, game.rightCombat };
                foreach (var fighter in fighters)
                {
                    fighter.battleSfx = null;
                    fighter.battleVfx = null;
                    fighter.hitEffect = null;
                    if (!fighter.Initialize())
                        throw new InvalidOperationException("Cannot initialize " + fighter.name);
                }
                foreach (var source in fighters)
                foreach (int direction in new[] { 1, -1 })
                foreach (bool lethal in installed ? new[] { false, true } : new[] { false })
                {
                    var target = fighters.Single(f => f != source);
                    foreach (var fighter in fighters)
                        fighter.ResetCombat();
                    var move = installed ? source.heavyCombatMoves.Single(m => m.moveName == ActionId)
                        : MakeMove(source, target);
                    source.transform.position = Vector3.zero;
                    target.transform.position = Vector3.right * move.attackRange * direction;
                    if (!move.IsValid || !move.sourcePair.Valid || !source.ExecuteAttack(move, target, lethal))
                        throw new InvalidOperationException("Rejected Eragon pair on " + source.name);
                    var pair = source.SourcePlayback;
                    try
                    {
                        RequireAnimatedPair(pair, report);
                        string stem = source.name + "_" + direction + "_" + lethal;
                        RequireFiveCycles(pair, game.battleSfx.bank, report);
                        RequireWhiteBlood(pair, game.battleSfx.bank);
                        var times = Enumerable.Range(0, 31).Select(i => pair.Duration * i / 30f).ToArray();
                        foreach (float time in times)
                        {
                            pair.EvaluateAt(time);
                            RequireGripCapsule(pair);
                            foreach (var fighter in fighters)
                            {
                                var hips = fighter.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
                                if (!float.IsFinite(hips.sqrMagnitude))
                                    throw new InvalidOperationException("Non-finite Eragon pose.");
                            }
                        }
                        report.AppendLine("PASS " + stem + "; attack=" + move.attackAnim.name +
                            "; hit=" + move.hitAnim.name + "; seconds=" + pair.Duration);
                        pair.EvaluateAt(ContactSeconds);
                    }
                    finally
                    {
                        pair.Cancel();
                    }
                    if (source.IsBusy || target.IsBusy)
                        throw new InvalidOperationException("Eragon cancellation left a fighter busy.");
                }
                if (installed)
                {
                    RequireWhiteBloodScope(fighters, game.battleSfx.bank);
                    foreach (var fighter in fighters)
                    {
                        var move = fighter.heavyCombatMoves.Single(m => m.moveName == ActionId);
                        if (move.requiresExplicitSelection || !move.actionDefinition ||
                            move.actionDefinition.Validate(move, game.battleSfx.bank).Any())
                            throw new InvalidOperationException("Invalid registered Eragon heavy action.");
                        foreach (var clip in new[] { move.attackAnim, move.hitAnim })
                            if (UnityEditor.AnimationUtility.GetAnimationClipSettings(clip).loopTime)
                                throw new InvalidOperationException("Eragon combat clip still loops.");
                    }
                    CombatExpansionSceneActionSave.ValidatePreservation();
                }
                File.WriteAllText(Output + (installed ? "/Validation.txt" : "/Inspection.txt"), report.ToString());
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(scene);
                for (int i = 0; i < properties.Length; i++)
                    properties[i].SetValue(null, singletons[i]);
            }
        }

        static void RequireAnimatedPair(FrankBattlePairPlayback pair, StringBuilder report)
        {
            pair.EvaluateAt(.12f);
            var probes = new[] { new MotionProbe(pair.AttackerActor), new MotionProbe(pair.ReceiverActor) };
            foreach (float seconds in new[] { .2f, .3f, .42f })
            {
                pair.EvaluateAt(seconds);
                foreach (var probe in probes)
                    probe.Observe();
            }
            foreach (var probe in probes)
            {
                probe.RequireMotion();
                report.AppendLine(probe.Summary);
            }
        }

        static void RequireFiveCycles(FrankBattlePairPlayback playback, BattleSfxBank bank, StringBuilder report)
        {
            var move = playback.Move;
            float cycle = move.attackAnim.length;
            var data = move.sourcePair;
            if (!data.attacks || !data.reactions || data.attacks.steps.Length != RepeatCount ||
                data.reactions.segments.Length != RepeatCount ||
                Mathf.Abs(playback.Duration - cycle * RepeatCount) > .0001f ||
                Quaternion.Angle(data.receiverRotation, Quaternion.identity) > .001f)
                throw new InvalidOperationException("Eragon must use five cycles with the reversed receiver facing.");
            if (Quaternion.Angle(playback.AttackerActor.transform.rotation,
                playback.ReceiverActor.transform.rotation) > .001f)
                throw new InvalidOperationException("Eragon receiver did not rotate with the lane direction.");
            float[] contacts = BattleHitDamageSequence.ContactTimes(bank.FindMove(move), playback.Duration);
            if (contacts.Length != RepeatCount)
                throw new InvalidOperationException("Eragon must present one contact per cycle.");
            for (int index = 0; index < RepeatCount; index++)
            {
                if (Mathf.Abs(contacts[index] - (index * cycle + ContactSeconds)) > .0001f)
                    throw new InvalidOperationException("Eragon contact does not match its cycle.");
                playback.EvaluateAt(index * cycle + .12f);
                var probes = new[] { new MotionProbe(playback.AttackerActor), new MotionProbe(playback.ReceiverActor) };
                playback.EvaluateAt(index * cycle + .35f);
                foreach (var probe in probes)
                {
                    probe.Observe();
                    probe.RequireMotion();
                    report.AppendLine("Cycle " + (index + 1) + ": " + probe.Summary);
                }
            }
            report.AppendLine("PASS five cycles; duration=" + playback.Duration + "; contacts=" + contacts.Length);
        }

        internal sealed class MotionProbe
        {
            readonly FrankTestActor actor;
            readonly Transform[] source, target;
            readonly Quaternion[] sourceBefore, targetBefore;
            float sourceDegrees, targetDegrees;

            public MotionProbe(FrankTestActor actor)
            {
                this.actor = actor;
                var pose = actor.Pose;
                if (!pose.driver.isHuman || pose.driver.avatar != pose.sourceHumanAvatar)
                    throw new InvalidOperationException("Humanoid clip is bound to an incompatible source Animator.");
                source = pose.limbs.SelectMany(limb => new[] { limb.sourceUpper, limb.sourceMiddle }).ToArray();
                target = pose.limbs.SelectMany(limb => new[] { limb.upper, limb.middle }).ToArray();
                sourceBefore = source.Select(bone => bone.localRotation).ToArray();
                targetBefore = target.Select(bone => bone.localRotation).ToArray();
            }

            public void Observe()
            {
                for (int i = 0; i < source.Length; i++)
                {
                    sourceDegrees = Mathf.Max(sourceDegrees,
                        Quaternion.Angle(sourceBefore[i], source[i].localRotation));
                    targetDegrees = Mathf.Max(targetDegrees,
                        Quaternion.Angle(targetBefore[i], target[i].localRotation));
                }
            }

            public void RequireMotion()
            {
                if (sourceDegrees < .5f || targetDegrees < .5f)
                    throw new InvalidOperationException("Stationary/T-pose source or visible skeleton: " + Summary);
            }

            public string Summary => actor.characterName + "/" + actor.clip.name +
                $" sourceMotion={sourceDegrees:F3}deg visibleMotion={targetDegrees:F3}deg";
        }
    }
}
