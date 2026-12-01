using UnityEngine;

/// <summary>Stage directions in the attacker's coordinate system. Contact times come from the paired clip.</summary>
internal readonly struct BattleUltimateScore
{
    internal enum Shape { Halo, Crescent, Lance, Split, Fault, Coil, Tracer }

    public readonly Shape shape;
    public readonly Color tint;
    public readonly float entryYaw, finishYaw, elevation, strokeAngle;
    public readonly int strokes;
    public readonly bool offHand;

    BattleUltimateScore(Shape shape, uint rgb, float entry, float finish, float elevation, float angle,
        int strokes, bool offHand = false)
    {
        this.shape = shape;
        tint = new Color((rgb >> 16) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);
        entryYaw = entry;
        finishYaw = finish;
        this.elevation = elevation;
        strokeAngle = angle;
        this.strokes = strokes;
        this.offHand = offHand;
    }

    public static bool TryFind(string move, out BattleUltimateScore score)
    {
        // The two fighters share the direction, but mirror the camera and use their own contact anchors.
        score = move switch
        {
            "Heavy_5" => new(Shape.Halo, 0x58dcff, -32, 24, -7, 12, 3, true),
            "Heavy_6" => new(Shape.Crescent, 0xff9b41, 24, -22, -9, 54, 2),
            "Heavy_7" => new(Shape.Lance, 0x69f4d1, -26, 17, 4, 6, 3),
            "Heavy_2" => new(Shape.Fault, 0xff693c, 18, -32, 17, 69, 4),
            "Heavy_8" => new(Shape.Split, 0x5ce7ff, -17, 30, 6, 38, 2, true),
            "Heavy_Katana" => new(Shape.Split, 0xff638d, -34, 12, -6, 7, 1),
            "Heavy_Assassin" => new(Shape.Coil, 0xb880ff, 28, -26, 12, 38, 3),
            "Frank_GreatSword_Attack_Ambush" => new(Shape.Lance, 0xffce66, -36, 16, -8, 18, 1),
            "Frank_GreatSword_Attack_Execution1" => new(Shape.Crescent, 0xff744a, -22, 32, -6, 12, 3),
            "Frank_GreatSword_Attack_Execution2" => new(Shape.Fault, 0xffc267, 32, -15, 21, 90, 2),
            "Frank_GreatSword_Attack_Execution3" => new(Shape.Coil, 0xfaa051, -18, 33, 9, 62, 2),
            "Samurai_Execution01" => new(Shape.Crescent, 0xb1e6ff, 32, -18, -5, -32, 1),
            "Samurai_Execution10" => new(Shape.Split, 0xef6376, -28, 32, 15, 70, 3),
            "combo_01" => new(Shape.Tracer, 0xffb04a, -30, 20, 6, 12, 3),
            "combo_02" => new(Shape.Tracer, 0x5edbff, 32, -22, -7, -22, 5),
            "combo_03" => new(Shape.Halo, 0xac8bff, -24, 36, 12, 52, 2),
            "Heavy_Eragon_Standing" => new(Shape.Fault, 0x88f5cc, 33, -30, -8, 36, 5),
            _ => default
        };
        return score.strokes > 0;
    }
}
