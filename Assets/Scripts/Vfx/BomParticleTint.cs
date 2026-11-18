using UnityEngine;

/// <summary>Recolours instances while retaining authored opacity curves and random-alpha variation.</summary>
public static class BomParticleTint
{
    public static ParticleSystem.MinMaxGradient Recolor(ParticleSystem.MinMaxGradient source, Color tint)
    {
        switch (source.mode)
        {
            case ParticleSystemGradientMode.TwoColors:
                return new ParticleSystem.MinMaxGradient(Tint(source.colorMin, tint), Tint(source.colorMax, tint));
            case ParticleSystemGradientMode.TwoGradients:
                return new ParticleSystem.MinMaxGradient(Gradient(source.gradientMin, tint),
                    Gradient(source.gradientMax, tint));
            case ParticleSystemGradientMode.Gradient:
            case ParticleSystemGradientMode.RandomColor:
                var result = new ParticleSystem.MinMaxGradient(Gradient(source.gradient, tint));
                result.mode = source.mode;
                return result;
            default: return new ParticleSystem.MinMaxGradient(Tint(source.color, tint));
        }
    }

    private static Color Tint(Color source, Color tint) => new Color(tint.r, tint.g, tint.b, source.a * tint.a);

    private static Gradient Gradient(Gradient source, Color tint)
    {
        if (source == null) return new Gradient();
        var colours = source.colorKeys;
        var opacity = source.alphaKeys;
        for (int i = 0; i < colours.Length; i++) colours[i].color = Tint(colours[i].color, tint);
        for (int i = 0; i < opacity.Length; i++) opacity[i].alpha *= tint.a;
        return new Gradient { colorKeys = colours, alphaKeys = opacity, mode = source.mode };
    }
}
