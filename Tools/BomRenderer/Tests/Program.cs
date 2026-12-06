using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static int assertions;

    private static void Main()
    {
        Distribution();
        PublicationMapping();
        Reconciliation();
        AllAcknowledgementRatios();
        AuthoredManifests();
        SlotContract();
        StateContract();
        InboxContract();
        TelemetryContract();
        StandbyContract();
        RageContract();
        RageChargeContract();
        HeavyTimingContract();
        Console.WriteLine("PASS: " + assertions + " damage, slot, state and sequence assertions.");
    }

    private static void Check(bool condition, string message)
    {
        assertions++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static BomDamagePlan Build(int contacts, params long[] losses)
    {
        var timeline = new JArray(losses.Select((loss, index) => new JObject {
            ["hitIndex"] = index + 1, ["hpLoss"] = loss, ["blockLoss"] = 0
        }));
        return Build(contacts, timeline);
    }

    private static BomDamagePlan Build(int contacts, JArray timeline)
    {
        if (!BomDamagePlan.TryCreate(new JObject { ["hitTimeline"] = timeline }, contacts,
            out var plan, out string error)) throw new InvalidOperationException(error);
        return plan;
    }

    private static void Distribution()
    {
        var even = Build(9, 900);
        Check(Enumerable.Range(1, 9).All(i => even.VisualHit(i).Value<long>("hpLoss") == 100),
            "One server hit distributes over nine authored contacts.");
        var remainder = Build(9, 1005);
        var portions = Enumerable.Range(1, 9).Select(i => remainder.VisualHit(i).Value<long>("hpLoss")).ToArray();
        Check(portions.Sum() == 1005 && portions.Max() - portions.Min() == 1, "Integer remainder is conserved.");
        Check(Build(9, 2).PresentedHp(9) == 2, "Tiny totals do not gain invented minimum damage.");
        var uneven = Build(3, 5, 90, 0, 10);
        Check(Enumerable.Range(1, 3).All(i => uneven.VisualHit(i).Value<long>("hpLoss") == 35),
            "Original hit weights do not restrict the visual split.");
        var block = Build(9, new JArray(new JObject { ["hpLoss"] = 101, ["blockLoss"] = 20 }));
        Check(block.PresentedHp(9) == 101 && block.PresentedBlock(9) == 20, "HP and Block totals stay separate.");
        var mixed = Build(2, new JArray(
            new JObject { ["hpLoss"] = 500, ["blockLoss"] = 100, ["miss"] = true },
            new JObject { ["hpLoss"] = 100, ["blockLoss"] = 10 }));
        Check(mixed.TotalHpLoss == 100 && mixed.TotalBlockLoss == 10 && !mixed.AllMiss,
            "Missed server entries never add damage.");
        var miss = Build(9, new JArray(new JObject { ["hpLoss"] = 900, ["miss"] = true }));
        Check(miss.TotalHpLoss == 0 && miss.VisualHit(1).Value<bool>("miss"), "All-miss actions remain misses.");
        Check(Build(3, -10, 20).TotalHpLoss == 20, "Negative loss cannot become healing.");
        Check(Build(9, long.MaxValue).PresentedHp(9) == long.MaxValue, "Division does not overflow.");
        var invalid = new JObject { ["hitTimeline"] = new JArray(new JObject { ["hpLoss"] = 1 }) };
        Check(!BomDamagePlan.TryCreate(invalid, 0, out _, out _), "A clip without contacts is rejected.");
        Check(!BomDamagePlan.TryCreate(new JObject { ["hitTimeline"] = new JArray() }, 9, out _, out _),
            "An empty server timeline does not invent a total.");
        invalid["hitTimeline"] = new JArray(new JObject { ["hpLoss"] = long.MaxValue },
            new JObject { ["hpLoss"] = 1 });
        Check(!BomDamagePlan.TryCreate(invalid, 9, out _, out _), "Overflowing input totals are rejected.");
        invalid["hitTimeline"] = new JArray(new JObject { ["hpLoss"] = "invalid" });
        Check(!BomDamagePlan.TryCreate(invalid, 9, out _, out _), "Malformed loss is rejected.");
    }

    private static void PublicationMapping()
    {
        for (int server = 1; server <= 12; server++)
        for (int visual = 1; visual <= 12; visual++)
        {
            var plan = Build(visual, Enumerable.Repeat(10L, server).ToArray());
            int last = 0;
            for (int i = 1; i <= visual; i++)
            {
                int current = plan.ServerHitsThroughVisual(i);
                Check(current >= last && current <= server, "Wire indices stay monotonic and in range.");
                last = current;
            }
            Check(last == server, "The final visual contact publishes every original BE hit.");
        }
        Check(Build(9, 900).ServerHitsThroughVisual(8) == 0, "One BE hit is not published prematurely.");
        Check(Build(1, 100, 200, 300).ServerHitsThroughVisual(1) == 3,
            "A single visual hit can publish the cumulative BE watermark.");
    }

    private static void AuthoredManifests()
    {
        foreach (string side in new[] { "A", "B" })
        {
            string path = Path.Combine(AppContext.BaseDirectory, "manifest-" + side + ".json");
            var rows = JArray.Parse(File.ReadAllText(path));
            Check(rows.Count == 26, "The actual fighter manifest is loaded.");
            foreach (var row in rows)
            {
                int contacts = row.Value<int>("hitCount");
                var plan = Build(contacts, 1001);
                Check(plan.PresentedHp(contacts) == 1001, "One BE hit supports " + row.Value<string>("animationId"));
                Check(plan.VisualHitCount == ((JArray)row["contactSeconds"]).Count,
                    "Distribution follows the authored contact count.");
            }
        }
    }
}
