using System.Collections.Generic;
using Newtonsoft.Json.Linq;

/// <summary>Reads server status layers; does not calculate, stack or apply combat effects.</summary>
public static class BomEffectPresentation
{
    public static readonly string[] Known = {
        "WEAKEN", "VULNERABILITY", "ANTI_HEAL", "BURN", "POISON", "BLEED",
        "ARMOR_BREAK", "ENERGY_DRAIN", "CRIT", "BLIND"
    };

    public static IEnumerable<(string kind, int turns)> Active(JObject status, int turnNo)
    {
        var layers = new Dictionary<string, int>();
        if (status?["effects"] is JArray effects)
            foreach (var effect in effects)
            {
                string kind = effect.Value<string>("kind");
                int from = effect.Value<int?>("fromTurn") ?? turnNo;
                int until = effect.Value<int?>("untilTurn") ?? turnNo;
                if (System.Array.IndexOf(Known, kind) < 0 || turnNo < from || turnNo > until) continue;
                if (!layers.TryGetValue(kind, out int previous) || until - turnNo > previous)
                    layers[kind] = until - turnNo;
            }
        foreach (var layer in layers) yield return (layer.Key, layer.Value);
    }

    public static string Summary(JObject status, int turnNo)
    {
        string text = "";
        foreach (var entry in Active(status, turnNo)) text += entry.kind + "(" + entry.turns + ")  ";
        return text;
    }
}
