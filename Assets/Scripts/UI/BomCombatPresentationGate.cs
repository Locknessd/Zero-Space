using System.Collections.Generic;
using Newtonsoft.Json.Linq;

/// <summary>Bounded cosmetic deduplication, independent of primary/standby signal authorization.</summary>
public sealed class BomCombatPresentationGate
{
    private readonly Dictionary<string, int> hits = new Dictionary<string, int>(64);
    private readonly Queue<string> order = new Queue<string>(64);
    public string MatchId { get; private set; }
    public bool ResultConsumed { get; private set; }

    public bool Observe(string matchId)
    {
        if (matchId == MatchId) return false;
        MatchId = matchId;
        ResultConsumed = false;
        hits.Clear();
        order.Clear();
        return true;
    }

    public bool Hit(string actionId, int index)
    {
        if (string.IsNullOrEmpty(MatchId) || ResultConsumed || string.IsNullOrEmpty(actionId) || index < 1)
            return false;
        if (hits.TryGetValue(actionId, out int previous))
        {
            if (index <= previous) return false;
        }
        else
        {
            if (order.Count == 64) hits.Remove(order.Dequeue());
            order.Enqueue(actionId);
        }
        hits[actionId] = index;
        return true;
    }

    public bool Result(JObject payload, bool animate)
    {
        if (ResultConsumed || string.IsNullOrEmpty(MatchId)) return false;
        ResultConsumed = true;
        return animate && IsKnockout(payload);
    }

    public static bool IsKnockout(JObject payload)
    {
        string winner = payload?.Value<string>("winner");
        string reason = payload?.Value<string>("reason") ?? payload?.Value<string>("endReason");
        return (winner == "A" || winner == "B") && reason == "KO";
    }
}
