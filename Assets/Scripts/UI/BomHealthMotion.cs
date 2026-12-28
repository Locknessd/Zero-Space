using System;

/// <summary>One retargetable visual clock. Never writes gameplay HP or creates competing tweens.</summary>
public sealed class BomHealthMotion
{
    public float Main { get; private set; }
    public float Trail { get; private set; }
    public float Target { get; private set; }
    public long Health { get; private set; }
    public long Maximum { get; private set; }
    public bool Initialized { get; private set; }
    private float mainFrom, trailFrom, elapsed;

    public void Set(long hp, long maximum, bool immediate)
    {
        maximum = Math.Max(0, maximum);
        hp = Math.Max(0, Math.Min(hp, maximum));
        if (Initialized && hp == Health && maximum == Maximum && !immediate) return;
        immediate |= !Initialized || maximum != Maximum;
        float next = maximum > 0 ? (float)((double)hp / maximum) : 0;
        bool heal = next > Target;
        Health = hp;
        Maximum = maximum;
        Initialized = true;
        mainFrom = Main;
        trailFrom = Math.Max(Trail, Main);
        Target = next;
        elapsed = 0;
        if (immediate)
        {
            Main = Trail = mainFrom = trailFrom = next;
        }
        else if (heal)
        {
            // Healing synchronizes separately: never reveal a cream "damage" chip for restored HP.
            Main = Trail = mainFrom = trailFrom = next;
        }
        if (hp == 0) Main = mainFrom = 0;
    }

    public void Advance(float delta, BomCombatPresentationSettings settings)
    {
        if (!Initialized) return;
        elapsed += Math.Max(0, delta);
        float u = Clamp(elapsed / Math.Max(.001f, settings.mainSeconds));
        Main = mainFrom + (Target - mainFrom) * (1 - (1 - u) * (1 - u) * (1 - u));
        float v = Clamp((elapsed - settings.trailHold) / Math.Max(.001f, settings.trailSeconds));
        float ease = v < .5f ? 4 * v * v * v : 1 - (float)Math.Pow(-2 * v + 2, 3) / 2;
        Trail = Math.Max(Main, trailFrom + (Target - trailFrom) * ease);
        Main = Clamp(Main);
        Trail = Clamp(Trail);
    }

    public static float Clamp(float value) => Math.Max(0, Math.Min(1, value));
}
