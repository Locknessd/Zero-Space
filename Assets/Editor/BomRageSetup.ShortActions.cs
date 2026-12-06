using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        static bool IsShortAction(CombatTripletData move) => move != null &&
            (move.moveName.StartsWith("SlapFace_", StringComparison.Ordinal) ||
             move.moveName.StartsWith("KickGroin_", StringComparison.Ordinal));

        [MenuItem("Tools/Battle/RAGE/Validate short slap and kick actions")]
        public static void ValidateShortActions()
        {
            int checks = 0;
            var report = new StringBuilder("Offline short-action validation; isolated preview, no network.\n");
            using (var preview = new Preview())
            {
                var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
                var bank = game.battleSfx.bank;
                foreach (var source in preview.Fighters)
                {
                    var target = preview.Fighters.Single(f => f != source);
                    var moves = source.lightCombatMoves.Where(IsShortAction).ToArray();
                    Require(moves.Length == 4, "Four shortened actions on " + source.name, ref checks);
                    foreach (var move in moves)
                    {
                        RequireValid(move, bank);
                        float duration = BomAnimationTimeline.Duration(move);
                        float original = BomAnimationTimeline.UntrimmedDuration(move);
                        var contacts = BattleHitDamageSequence.ContactTimes(bank.FindMove(move), duration);
                        Require(duration >= 1.4f && duration <= 2f && duration < original,
                            "Shortened shared clock: " + move.moveName, ref checks);
                        Require(contacts.Length == 1 && contacts[0] + .3f < duration,
                            "One original contact and retained follow-through", ref checks);
                        Require(Mathf.Abs(BomAnimationTimeline.EstimatedTotal(move) - duration - .3f) < .0001f,
                            "Deadline estimate includes the existing standing blend", ref checks);
                        report.Append(FormattableString.Invariant(
                            $"{source.name}/{move.moveName}: source={original:F3}s motion={duration:F3}s "));
                        report.AppendLine(FormattableString.Invariant(
                            $"contact={contacts[0]:F3}s total={duration + .3f:F3}s"));
                        CheckShortPlayback(source, target, move, contacts[0], false, ref checks);
                        CheckShortPlayback(source, target, move, contacts[0], true, ref checks);
                    }
                    foreach (var move in source.lightCombatMoves.Concat(source.heavyCombatMoves)
                        .Where(m => m != null && !IsShortAction(m)))
                        Require(BomAnimationTimeline.Duration(move) == BomAnimationTimeline.UntrimmedDuration(move),
                            "Unrelated motion duration preserved: " + move.moveName, ref checks);
                }
            }
            report.AppendLine("PASS: " + checks + " duration/contact/recovery/KO assertions.");
            report.AppendLine("No source FBX, scene, animation contact, damage or networking was rewritten.");
            report.AppendLine("PENDING: live Play Mode visual feel and BE action acceptance; no player rebuild.");
            File.WriteAllText("Temp/FrankRetarget/ShortActionsValidation.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        static void CheckShortPlayback(CharacterCombat source, CharacterCombat target, CombatTripletData move,
            float contact, bool down, ref int checks)
        {
            PositionPair(source, target, move);
            Require(source.ExecuteAttack(move, target, false), "Short native pair starts", ref checks);
            var pair = source.SourcePlayback;
            int observed = 0;
            int completed = 0;
            bool hit = false;
            Action<CharacterCombat, int, bool> ended = (fighter, id, ok) => { if (ok) completed++; };
            source.SequenceEnded += ended;
            pair.TimelineAdvanced += (p, time) =>
            {
                if (!hit && time >= contact)
                {
                    hit = true;
                    observed++;
                }
            };
            try
            {
                pair.ShouldHoldReceiverDown = () => down;
                float end = pair.Duration;
                pair.EvaluateAt(end + 10);
                Require(Mathf.Abs(pair.SampleTime - end) < .0001f, "Preview cannot sample conversation", ref checks);
                pair.AdvanceTo(end + 10);
                Require(observed == 1, "Crossing trimmed duration retains one contact", ref checks);
                Invoke(pair, "LateUpdate");
                Require(pair.IsRecovering && completed == 0, "Ownership retained during standing blend", ref checks);
                if (down)
                    Require(target.IsServerDownPoseHeld && !target.Animator.enabled,
                        "Server-down pose owns the disabled receiver Animator", ref checks);
                Vector3 held = target.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
                for (int frame = 0; frame < 30 && pair.Playing; frame++)
                {
                    pair.PrepareRecoveryPoseEvaluation();
                    source.Animator.Update(1f / 60);
                    // Explicit Animator.Update evaluates even a disabled controller in Editor probes.
                    // Match the real Player loop: a held-down receiver must not be evaluated.
                    if (target.Animator.enabled) target.Animator.Update(1f / 60);
                    pair.EvaluateRecoveryPose();
                    Invoke(pair, "LateUpdate");
                }
                Require(!pair.Playing && completed == 1 && observed == 1 && source.LastSequenceSucceeded,
                    "Completes once after short recovery without replay", ref checks);
                if (down)
                    Require(Vector3.Distance(held, target.Animator.GetBoneTransform(HumanBodyBones.Hips).position) < .001f,
                        "Server-down receiver does not stand up", ref checks);
                else
                    Require(target.LastSequenceSucceeded && !source.IsBusy && !target.IsBusy,
                        "Both living fighters released", ref checks);
                Invoke(pair, "LateUpdate");
                Require(completed == 1 && observed == 1, "No duplicate completion/contact", ref checks);
            }
            finally
            {
                source.SequenceEnded -= ended;
                pair.Cancel();
                source.ResetCombat();
                target.ResetCombat();
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateShortRageActions() => BomRageSetup.ValidateShortActions();
    }
}
