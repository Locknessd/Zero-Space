using System;
using Newtonsoft.Json.Linq;

/// <summary>Spreads server HP/Block totals over authored contacts without changing the wire action.</summary>
public sealed class BomDamagePlan
{
    private readonly long[] serverHp;
    private readonly long[] serverBlock;
    public int ServerHitCount => serverHp.Length - 1;
    public int VisualHitCount { get; }
    public long TotalHpLoss => serverHp[ServerHitCount];
    public long TotalBlockLoss => serverBlock[ServerHitCount];
    public bool AllMiss { get; }

    private BomDamagePlan(long[] hp, long[] block, int contacts, bool allMiss)
    {
        serverHp = hp;
        serverBlock = block;
        VisualHitCount = contacts;
        AllMiss = allMiss;
    }

    public static bool TryCreate(JObject action, int contacts, out BomDamagePlan plan, out string error)
    {
        plan = null;
        error = "";
        if (contacts <= 0)
        {
            error = "Animation has no authored contacts.";
            return false;
        }
        if (!(action?["hitTimeline"] is JArray timeline) || timeline.Count == 0)
        {
            error = "Action has no server HP/Block totals in hitTimeline.";
            return false;
        }
        var hp = new long[timeline.Count + 1];
        var block = new long[timeline.Count + 1];
        bool allMiss = true;
        try
        {
            for (int i = 0; i < timeline.Count; i++)
            {
                if (!(timeline[i] is JObject hit)) throw new FormatException("Invalid hitTimeline entry.");
                bool miss = hit.Value<bool?>("miss") == true;
                allMiss &= miss;
                hp[i + 1] = checked(hp[i] + (miss ? 0 : Loss(hit, "hpLoss")));
                block[i + 1] = checked(block[i] + (miss ? 0 : Loss(hit, "blockLoss")));
            }
        }
        catch (Exception exception) when (exception is OverflowException || exception is FormatException ||
            exception is InvalidCastException)
        {
            error = "Invalid HP/Block totals: " + exception.Message;
            return false;
        }
        plan = new BomDamagePlan(hp, block, contacts, allMiss);
        return true;
    }

    private static long Loss(JObject hit, string name)
    {
        var value = hit[name];
        if (value == null || value.Type == JTokenType.Null) return 0;
        if ((value.Type != JTokenType.Integer && value.Type != JTokenType.String) ||
            !long.TryParse(value.ToString(), out long loss)) throw new FormatException("Invalid " + name + ".");
        return Math.Max(0, loss);
    }

    public JObject VisualHit(int index)
    {
        if (index <= 0 || index > VisualHitCount) throw new ArgumentOutOfRangeException(nameof(index));
        long hp = Portion(TotalHpLoss, index);
        return new JObject {
            ["hitIndex"] = index,
            ["hpLoss"] = hp,
            ["blockLoss"] = Portion(TotalBlockLoss, index),
            ["damage"] = hp,
            ["miss"] = AllMiss
        };
    }

    private long Portion(long total, int index) => total / VisualHitCount +
        (index <= total % VisualHitCount ? 1 : 0);

    private long Presented(long total, int index)
    {
        index = Math.Max(0, Math.Min(index, VisualHitCount));
        return total / VisualHitCount * index + Math.Min((long)index, total % VisualHitCount);
    }

    public long PresentedHp(int index) => Presented(TotalHpLoss, index);
    public long PresentedBlock(int index) => Presented(TotalBlockLoss, index);
    public long ServerHp(int index) => serverHp[Math.Max(0, Math.Min(index, ServerHitCount))];
    public long ServerBlock(int index) => serverBlock[Math.Max(0, Math.Min(index, ServerHitCount))];

    // The BE still expects its original 1..N hit indices. It accepts a cumulative publication watermark.
    // With one BE hit and nine visual hits, publish hit 1 at the ninth contact, not at the first one.
    public int ServerHitsThroughVisual(int index) => (int)((long)Math.Max(0, Math.Min(index, VisualHitCount)) *
        ServerHitCount / VisualHitCount);
}
