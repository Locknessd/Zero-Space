using UnityEngine;

/// <summary>Shares the installed pair player's motion-duration rules with renderer validation.</summary>
public static class BomAnimationTimeline
{
    public static float EstimatedTotal(CombatTripletData move)
    {
        if (move == null) return 0;
        var pair = move.sourcePair;
        float standing = pair?.standingRecoverySeconds ?? 0;
        float attacker = pair?.attackerGetUp ? pair.attackerGetUp.length : standing;
        var recovery = move.grapple ? move.grapple.For(move.grappleOutcome)?.getUp : pair?.getUp ?? move.getUpAnim;
        return Duration(move) + Mathf.Max(attacker, recovery ? recovery.length : standing);
    }

    public static float Duration(CombatTripletData move)
    {
        float duration = UntrimmedDuration(move);
        if (move == null || move.grapple || move.sourcePair == null) return duration;
        float end = move.actionDefinition ? move.actionDefinition.motionEndSeconds : 0;
        return end > 0 && float.IsFinite(end) ? Mathf.Min(duration, end) : duration;
    }

    public static float UntrimmedDuration(CombatTripletData move)
    {
        if (move == null) return 0;
        if (move.grapple && move.grapple.For(move.grappleOutcome) != null)
            return move.grapple.decisionSeconds + move.grapple.For(move.grappleOutcome).Duration;
        var pair = move.sourcePair;
        if (pair == null || !pair.Valid) return move.attackAnim ? move.attackAnim.length : 0;
        return Mathf.Max(pair.attacks ? pair.attacks.Duration : pair.attack.length,
            pair.reactions ? pair.reactions.Duration : pair.reactionDelay + pair.reaction.length);
    }
}
