using System;

internal static partial class Program
{
    private static void HeavyTimingContract()
    {
        // Actual authored contact seconds: shield, spear, axe, katana and gun/sword combo.
        float[][] timelines = {
            new[] { 1.464583f, 2.263333f, 2.605f, 3.125f, 3.6525f, 4.214583f, 4.791667f },
            new[] { 1.191667f, 2.139583f, 2.4175f, 2.74f, 3.315833f, 3.697917f, 4.692083f, 5.5425f },
            new[] { 1.466667f, 2.3f, 3.472917f, 4.23125f },
            new[] { 1.45f, 2.252917f },
            new[] { .4f, .56666666f, 1.0666667f, 1.3583333f, 1.6750001f, 1.8166667f, 3.0333333f },
            new[] { 0f, .01f, .02f, .03f },
            new[] { .05f, .1f },
            new[] { 1f }
        };
        foreach (float[] contacts in timelines)
        {
            var originalContacts = (float[])contacts.Clone();
            var timing = BattleHeavyTiming.Create(contacts, (contacts.Length - 1) / 2);
            Check(timing.ExtraSecondsBound <= BattleHeavyTiming.MaximumExtraSeconds + .000001f,
                "Added cinematic delay must remain bounded for each whole sequence.");
            float end = contacts[contacts.Length - 1];
            double extra = 0;
            const float step = .0005f;
            float previous = timing.Rate(0);
            for (int i = 0; i * step <= end + .3f; i++)
            {
                float time = i * step;
                float baseline = BattleHeavyTiming.LegacyRate(time, contacts[0], end);
                float rate = timing.Rate(time);
                Check(float.IsFinite(rate) && rate >= .23999f && rate <= 1,
                    "Cinematic speed cannot freeze, speed up or become invalid.");
                Check(Math.Abs(timing.Rate(time, 0) - baseline) < .000001f,
                    "Disabling contact emphasis must exactly retain the original heavy envelope.");
                Check(timing.Rate(time, .5f) >= rate - .000001f,
                    "Reduced emphasis cannot be slower than full emphasis.");
                Check(Math.Abs(rate - previous) < .02f, "Slow-motion transitions must remain continuous.");
                previous = rate;
                extra += (1.0 / rate - 1.0 / baseline) * step;
            }
            Check(extra >= -.0001 && extra <= timing.ExtraSecondsBound + .001,
                "Numerically integrated added duration exceeded its conservative presentation budget.");
            for (int i = 0; i < contacts.Length; i++)
                Check(contacts[i] == originalContacts[i], "Timing must never rewrite authored contacts.");
            Check(Math.Abs(timing.Rate(end) - BattleHeavyTiming.LegacyRate(end, contacts[0], end)) < .000001f,
                "The existing final heavy strike must keep its original speed.");
            Check(Math.Abs(timing.Rate(end + .15f) -
                BattleHeavyTiming.LegacyRate(end + .15f, contacts[0], end)) < .000001f,
                "Follow-through must recover to the original unaccented speed.");
            if (contacts[0] > 0)
                Check(timing.Rate(end + .15f) == 1, "Normal heavy follow-through recovers to normal speed.");
            foreach (int fps in new[] { 20, 60, 144 })
            {
                int next = 0;
                float sourceTime = 0;
                int frames = 0;
                while (sourceTime < end + .2f && frames++ < 20000)
                {
                    sourceTime += timing.Rate(sourceTime) / fps;
                    while (next < contacts.Length && contacts[next] <= sourceTime) next++;
                }
                Check(next == contacts.Length && frames < 20000,
                    "Presentation-rate simulation must reach every contact at different frame rates.");
            }
        }
        var focused = BattleHeavyTiming.Create(new[] { 1f, 2f, 3f, 4f }, 1, .94f, 1.95f);
        Check(Math.Abs(focused.Rate(0) - .68f) < .000001f && focused.Rate(.4f) == 1 &&
            Math.Abs(focused.Rate(4) - .24f) < .000001f && focused.Rate(4.2f) == 1,
            "The existing 0.68x intro, normal travel, 0.24x finisher and normal release must be retained.");
        Check(focused.Rate(.93f) == 1 && focused.Rate(1) < .8f,
            "Opening focus starts at the authored swing rather than an unrelated earlier pose.");
        Check(focused.Rate(2) < .8f && focused.Rate(2.2f) == 1,
            "Middle focus must release promptly instead of slowing the whole combo.");
        Check(BattleHeavyTiming.Create(new[] { 1f, 2f }, 0).ExtraSecondsBound <= .12f,
            "Two-contact clips cannot receive duplicate opening/middle emphasis.");
        Check(BattleHeavyTiming.Create(new[] { 1f }, 0).ExtraSecondsBound == 0,
            "Single-contact clips keep the original finisher instead of stacking another window.");
        foreach (var invalid in new[] { new[] { float.NaN }, new[] { -1f }, new[] { 2f, 1f }, Array.Empty<float>() })
            Check(BattleHeavyTiming.Create(invalid, 0).Rate(.5f) == 1, "Invalid timing must fail safely.");
        Check(focused.Rate(float.NaN) == 1 && focused.Rate(1, float.NaN) == focused.Rate(1, 0),
            "Non-finite time or emphasis cannot poison animation playback.");
        for (int i = 0; i < 10000; i++) focused.Rate((i % 400) * .01f);
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100000; i++) focused.Rate((i % 400) * .01f);
        Check(GC.GetAllocatedBytesForCurrentThread() == allocatedBefore,
            "Per-frame cinematic timing evaluation must allocate zero managed bytes.");
        Console.WriteLine("PASS: heavy timing simulation, authored contacts, bounds, legacy blend and zero allocations.");
    }
}
