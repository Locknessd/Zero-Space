using System;

/// <summary>Bounded local animation envelope: contact hold, slow follow-through, smooth recovery.</summary>
public sealed class BomFinishingMotion
{
    private float age, freeze, slow, recovery, speed;
    public bool Active { get; private set; }
    public bool Holding => Active && age < freeze;
    public float Duration => freeze + slow + recovery;
    public float Rate
    {
        get
        {
            if (!Active) return 1;
            if (Holding) return 0;
            if (age < freeze + slow) return speed;
            float t = Clamp((age - freeze - slow) / Math.Max(.001f, recovery));
            return speed + (1 - speed) * t * t * (3 - 2 * t);
        }
    }

    public bool Begin(float holdSeconds, float slowSeconds, float recoverySeconds, float slowRate, float budget)
    {
        Reset();
        if (!float.IsFinite(budget) || budget < .12f || !float.IsFinite(holdSeconds) ||
            !float.IsFinite(slowSeconds) || !float.IsFinite(recoverySeconds) || !float.IsFinite(slowRate))
            return false;
        freeze = Math.Max(0, Math.Min(.3f, holdSeconds));
        slow = Math.Max(0, Math.Min(2, slowSeconds));
        recovery = Math.Max(.01f, Math.Min(.5f, recoverySeconds));
        speed = Math.Max(.1f, Math.Min(1, slowRate));
        // Conservative: the complete real-time envelope, not only the nominal added delay, must fit.
        float scale = Math.Min(1, budget / Duration);
        freeze *= scale;
        slow *= scale;
        recovery *= scale;
        age = 0;
        Active = true;
        return true;
    }

    public void Advance(float unscaledDelta)
    {
        if (!Active || !float.IsFinite(unscaledDelta) || unscaledDelta <= 0) return;
        age += unscaledDelta;
        if (age >= Duration) Active = false;
    }

    public void Reset()
    {
        Active = false;
        age = 0;
    }

    private static float Clamp(float value) => Math.Max(0, Math.Min(1, value));
}
