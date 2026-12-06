using System;
using UnityEngine;

public sealed partial class BattleUltimate
{
    [Header("Heavy cinematic contact timing")]
    [Tooltip("Emphasize authored opening/middle contacts. Zero keeps the previous intro/finisher timing.")]
    [Range(0, 1)] [SerializeField] float contactSlowMotionEmphasis = 1;
    BattleHeavyTiming heavyTiming;

    void PrepareTiming(float[] contacts, BattleSfxBank.Move timeline)
    {
        int middle = (contacts.Length - 1) / 2;
        float desired = contacts[middle];
        float nearest = float.PositiveInfinity;
        // Prefer a genuine heavy strike/thrust near the middle instead of slowing every combo tap.
        foreach (var cue in timeline?.cues ?? Array.Empty<BattleSfxBank.Cue>())
        {
            if (cue == null || cue.group != "heavy_hit" && cue.group != "stab_hit") continue;
            for (int i = 1; i < contacts.Length - 1; i++)
            {
                if (Mathf.Abs(contacts[i] - cue.seconds) > .0001f) continue;
                float distance = Mathf.Abs(contacts[i] - desired);
                if (distance >= nearest) continue;
                nearest = distance;
                middle = i;
            }
        }
        heavyTiming = BattleHeavyTiming.Create(contacts, middle, SwingBefore(0), SwingBefore(middle));

        float SwingBefore(int index)
        {
            float previous = index > 0 ? contacts[index - 1] : 0;
            float found = -1;
            foreach (var cue in timeline?.cues ?? Array.Empty<BattleSfxBank.Cue>())
                if (cue != null && cue.group != null && cue.group.EndsWith("_swing", StringComparison.Ordinal) &&
                    cue.seconds >= previous && cue.seconds < contacts[index] && cue.seconds > found)
                    found = cue.seconds;
            return found;
        }
    }
}
