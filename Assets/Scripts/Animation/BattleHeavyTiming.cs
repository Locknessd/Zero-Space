using System;

/// <summary>Contact-local accents layered over the existing heavy intro and finisher envelope.</summary>
internal readonly struct BattleHeavyTiming
{
    internal const float MaximumExtraSeconds = .12f;
    readonly float first, finish;
    readonly Beat opening, middle;
    readonly bool valid;
    internal float ExtraSecondsBound => opening.ExtraSecondsBound + middle.ExtraSecondsBound;

    BattleHeavyTiming(float first, float finish, Beat opening, Beat middle)
    {
        this.first = first;
        this.finish = finish;
        this.opening = opening;
        this.middle = middle;
        valid = true;
    }

    internal static BattleHeavyTiming Create(float[] contacts, int middleIndex,
        float openingSwing = -1, float middleSwing = -1)
    {
        if (contacts == null || contacts.Length == 0) return default;
        float previous = -1;
        foreach (float time in contacts)
        {
            if (!float.IsFinite(time) || time < 0 || time < previous) return default;
            previous = time;
        }
        var opening = MakeBeat(contacts, 0, openingSwing, .68f);
        var middle = middleIndex > 0 ? MakeBeat(contacts, middleIndex, middleSwing, .62f) : default;
        float bound = opening.ExtraSecondsBound + middle.ExtraSecondsBound;
        if (bound > MaximumExtraSeconds)
        {
            float scale = MaximumExtraSeconds / bound;
            opening = opening.Resize(scale);
            middle = middle.Resize(scale);
        }
        return new BattleHeavyTiming(contacts[0], contacts[contacts.Length - 1], opening, middle);
    }

    static Beat MakeBeat(float[] contacts, int index, float swing, float minimumRate)
    {
        // The existing strong finisher owns the last strike. Closely packed contacts stay snappy.
        if (index < 0 || index >= contacts.Length - 1) return default;
        float contact = contacts[index];
        if (contact > contacts[contacts.Length - 1] - .24f) return default;
        float previous = index > 0 ? contacts[index - 1] : 0;
        float lead = Math.Min(.11f, (contact - previous) * .25f);
        float tail = Math.Min(.055f, (contacts[index + 1] - contact) * .20f);
        if (float.IsFinite(swing) && swing >= previous && swing < contact)
            lead = Math.Min(lead, contact - swing);
        if (lead < .03f || tail < .015f) return default;
        return new Beat(contact, lead, tail, minimumRate);
    }

    internal float Rate(float seconds, float emphasis = 1)
    {
        if (!valid || !float.IsFinite(seconds)) return 1;
        float original = LegacyRate(seconds, first, finish);
        emphasis = float.IsFinite(emphasis) ? Clamp(emphasis) : 0;
        float focused = Math.Min(opening.Rate(seconds), middle.Rate(seconds));
        return Math.Min(original, 1 + (focused - 1) * emphasis);
    }

    internal static float LegacyRate(float seconds, float first, float finish)
    {
        float windup = 1 - Ease(0, Math.Min(first, .28f), seconds);
        float brace = Ease(finish - .18f, finish - .045f, seconds);
        float release = Ease(finish + .012f, finish + .12f, seconds);
        float intro = 1 + (.68f - 1) * windup;
        return intro + (.24f - intro) * (brace * (1 - release));
    }

    static float Clamp(float value) => Math.Max(0, Math.Min(1, value));
    static float Ease(float a, float b, float time)
    {
        float t = a == b ? 0 : Clamp((time - a) / (b - a));
        return t * t * (3 - 2 * t);
    }

    readonly struct Beat
    {
        readonly float contact, lead, tail, minimumRate;
        internal float ExtraSecondsBound => minimumRate > 0
            ? (lead + tail) * (1 / minimumRate - 1) : 0;

        internal Beat(float contact, float lead, float tail, float minimumRate)
        {
            this.contact = contact;
            this.lead = lead;
            this.tail = tail;
            this.minimumRate = minimumRate;
        }

        internal Beat Resize(float scale) => new Beat(contact, lead * scale, tail * scale, minimumRate);

        internal float Rate(float time)
        {
            if (lead <= 0 || tail <= 0 || time <= contact - lead || time >= contact + tail) return 1;
            float weight = time <= contact ? Ease(contact - lead, contact, time)
                : 1 - Ease(contact, contact + tail, time);
            return 1 + (minimumRate - 1) * weight;
        }
    }
}
