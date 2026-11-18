using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static partial class BomDownPoseValidation
{
    private static JObject ValidateZeroHpRecovery(CharacterCombat originalAttacker,
        CharacterCombat originalReceiver, string name, bool zeroHp)
    {
        using var fixture = new PoseFixture(originalAttacker, originalReceiver);
        var source = fixture.Source;
        var target = fixture.Target;
        var move = source.lightCombatMoves.Concat(source.heavyCombatMoves).Single(m => m.moveName == name);
        source.Animator.transform.position = new Vector3(-move.attackRange / 2, 0, 0);
        target.Animator.transform.position = new Vector3(move.attackRange / 2, 0, 0);
        Check(source.ExecuteAttack(move, target, false), "Cannot begin zero-HP regression " + name);
        var playback = source.SourcePlayback;
        playback.ShouldHoldReceiverDown = () => zeroHp;
        int sourceCompletions = 0;
        int targetCompletions = 0;
        source.SequenceEnded += (_, _, success) => { if (success) sourceCompletions++; };
        target.SequenceEnded += (_, _, success) => { if (success) targetCompletions++; };
        playback.EvaluateAt(playback.Duration);
        typeof(FrankRetarget.FrankBattlePairPlayback).GetMethod("CompleteSourceMotion", Private)
            .Invoke(playback, null);
        Check(target.IsServerDownPoseHeld == zeroHp, "Receiver recovery ignored its current HP.");
        Check(!target.IsDead, "Zero displayed HP must not decide the server match result.");
        if (zeroHp)
        {
            Check(!target.Animator.enabled && TorsoUp(target) <= .75f, "Zero-HP receiver started getting up.");
            Check(!target.Animator.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.GetUp"),
                "Zero-HP receiver entered GetUp before the held pose was applied.");
        }
        else Check(target.Animator.enabled, "Surviving receiver was frozen.");

        for (int frame = 0; frame < 900 && playback.Playing; frame++)
        {
            typeof(FrankRetarget.FrankBattlePairPlayback).GetMethod("Update", Private).Invoke(playback, null);
            if (source.Animator.enabled) source.Animator.Update(1f / 60);
            if (target.Animator.enabled) target.Animator.Update(1f / 60);
            typeof(FrankRetarget.FrankBattlePairPlayback).GetMethod("LateUpdate", Private).Invoke(playback, null);
            if (zeroHp) Check(target.IsServerDownPoseHeld && !target.Animator.enabled,
                "Receiver got up while the attacker was recovering.");
        }
        Check(!playback.Playing && !source.IsBusy && !target.IsBusy &&
            source.LastSequenceSucceeded && target.LastSequenceSucceeded,
            "Skipping get-up prevented successful animation completion.");
        Check(sourceCompletions == 1 && targetCompletions == 1, "Pair completion was missing or duplicated.");
        if (zeroHp)
        {
            float floor = SkinMinimum(target);
            Vector3 hips = target.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
            target.ResetCombatKeepingServerDownPose();
            source.ResetCombatKeepingServerDownPose();
            Check(target.IsServerDownPoseHeld && !target.IsDead && !target.Animator.enabled,
                "ACTION_ENDED released the zero-HP hold before BE sent KO.");
            Check(Vector3.Distance(hips, target.Animator.GetBoneTransform(HumanBodyBones.Hips).position) < .001f,
                "ACTION_ENDED changed the down pose.");
            Check(Mathf.Abs(SkinMinimum(target) - floor) < .001f, "Zero-HP hold changed floor contact.");
            if (name == "Light_1")
            {
                target.ReleaseUnconfirmedServerDownPose();
                Check(!target.IsServerDownPoseHeld && target.Animator.enabled && !target.IsDead,
                    "Authoritative healing did not release a provisional hold.");
            }
            else
            {
                target.HoldServerDownPose();
                Check(target.IsDead && target.IsServerDownPoseHeld &&
                    Vector3.Distance(hips, target.Animator.GetBoneTransform(HumanBodyBones.Hips).position) < .001f,
                    "Delayed DYING/KO restarted the fall or changed its pose.");
                target.ReleaseUnconfirmedServerDownPose();
                Check(target.IsServerDownPoseHeld, "Healing alone released a confirmed KO.");
                fixture.Render("ZeroHP-" + name + "-" + originalReceiver.name);
            }
            target.ClearServerDownPose();
            target.ResetCombat();
            Check(!target.IsServerDownPoseHeld && !target.IsDead && target.Animator.enabled,
                "REVIVED/new match did not restore animation.");
        }
        return new JObject {
            ["receiver"] = originalReceiver.name, ["move"] = name, ["zeroHp"] = zeroHp,
            ["sourceCompletions"] = sourceCompletions, ["targetCompletions"] = targetCompletions,
            ["regression"] = "zero HP skips get-up, completes once and awaits BE"
        };
    }
}
