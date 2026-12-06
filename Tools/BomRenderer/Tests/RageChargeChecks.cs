using System;
using System.Linq;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static void RageChargeContract()
    {
        var state = new BomBattleState();
        state.Reset("charge-regression", 1000000, "RAGE");
        var ordinary = JObject.Parse("{'kind':'ATTACK','slot':null,'finalOfTurn':true}");
        Check(state.TryReadAttack(ordinary, false, out bool unarmed, out var weapon, out _) && unarmed &&
            weapon == BomWeaponId.None && state.RequiredContactCount(ordinary) == 1,
            "RAGE ordinary ATTACK remains a separate one-contact unarmed action.");
        Check(!BomBattleState.UsesSkillPresentation(true, ordinary) &&
            BomBattleState.UsesSkillPresentation(false, ordinary),
            "Only ordinary RAGE attacks suppress extra skill presentation.");
        int[] pools = { 3, 1, 6, 8, 5, 2, 0, 9, 4, 7 };
        int[] counts = { 9, 4, 8, 7, 2, 9, 1, 1, 4, 7 };
        const long bottle = 4294967311L;
        for (int slot = 0; slot < 10; slot++)
        {
            int hits = counts[slot];
            var timeline = new JArray(Enumerable.Range(1, hits).Select(i => new JObject {
                ["hitIndex"] = i, ["hpLoss"] = bottle / hits + (i <= bottle % hits ? 1 : 0),
                ["blockLoss"] = 0, ["miss"] = false
            }));
            var release = new JObject {
                ["kind"] = "ATTACK", ["actor"] = "A", ["target"] = "B", ["slot"] = slot,
                ["damage"] = bottle, ["finalOfTurn"] = true, ["hitTimeline"] = timeline
            };
            Check(state.TryReadAttack(release, false, out bool plain, out var actual, out _) &&
                !plain && (int)actual == pools[slot],
                "RAGE releases must accept every slot through the BE slot table, even with legacy fallback off.");
            Check(state.RequiredContactCount(release) == hits &&
                BomBattleState.UsesSkillPresentation(true, release),
                "Slotted RAGE releases require server contact count and weapon VFX, including unarmed slot six.");
            Check(BomDamagePlan.TryCreate(release, hits, out var plan, out _), "Large charge plan is accepted.");
            Check(plan.TotalHpLoss == bottle && plan.VisualHitCount == plan.ServerHitCount &&
                Enumerable.Range(1, hits).Sum(i => plan.VisualHit(i).Value<long>("hpLoss")) == bottle,
                "Centi damage above Int32 capacity must be conserved across matching authored contacts.");
            for (int hit = 1; hit <= hits; hit++)
                Check(plan.ServerHitsThroughVisual(hit) == hit,
                    "Every matched visual hit publishes its corresponding 1..N BE milestone.");
            Check(BomBattleState.ShouldSendNearEnd(release, false) &&
                !BomBattleState.ShouldSendNearEnd(release, true),
                "Final-turn releases emit near_turn_end once, including the completion fallback.");
            Check(plan.ServerHitsThroughVisual(hits) == timeline.Count,
                "animation_ended must use the final authoritative BE hit count.");
        }
        foreach (JToken slot in new JToken[] { -1, 10, "3", 1.5 })
        {
            var invalid = new JObject { ["kind"] = "ATTACK", ["slot"] = slot };
            Check(!state.TryReadAttack(invalid, true, out _, out _, out _),
                "Malformed slotted charges cannot silently select an ordinary attack.");
        }
        var ultimate = JObject.Parse("{'kind':'ULTIMATE','slot':null,'finalOfTurn':false}");
        Check(!state.TryReadAttack(ultimate, true, out _, out _, out _) &&
            !BomBattleState.IsOrdinaryAttack(ultimate) && !BomBattleState.ShouldSendNearEnd(ultimate, false),
            "Legacy optional Ultimate remains distinct from ATTACK and retains its non-final boundary.");
        state.Snapshot(JObject.Parse(@"{'matchId':'charge-regression','rules':'RAGE','maxHp':1000000,
            'sides':{'A':{'ultimate':{'energy':3,'threshold':10,'charges':2,'chargeDamage':4294967311}}}}"));
        Check(state.A.Charges == 2 && state.A.ChargeDamage == bottle,
            "Snapshots recover queued charges and their 64-bit damage.");
        state.SkillCharges(JObject.Parse("{'side':'A','pending':1,'damage':4294967311,'released':true}"));
        Check(state.A.Charges == 1 && state.A.ChargeDamage == bottle && state.A.Energy == 3,
            "SKILL_CHARGES updates metadata without inventing an energy reset or animation.");
        state.SkillCharges(JObject.Parse("{'side':'unknown','pending':9,'damage':1}"));
        Check(state.A.Charges == 1, "Invalid charge sides must not affect another fighter.");
        state.SkillCharges(JObject.Parse("{'side':'A','pending':{},'damage':[]}"));
        Check(state.A.Charges == 1 && state.A.ChargeDamage == bottle,
            "Unknown charge metadata shapes must not interrupt the battle event stream.");
        state.Reset("next", 1000000, "RAGE");
        Check(state.A.Charges == 0 && state.A.ChargeDamage == 0, "Sequential matches clear queued-charge metadata.");
        state.Reset("legacy", 1000000, "SLOTS");
        Check(!state.TryReadAttack(new JObject { ["kind"] = "ATTACK", ["slot"] = 0 }, false,
            out _, out _, out _), "SLOTS still honors the existing explicit legacy-slot fallback setting.");
        var legacy = new JObject { ["kind"] = "ATTACK", ["slot"] = 0,
            ["hitTimeline"] = new JArray(new JObject()) };
        Check(state.TryReadAttack(legacy, true, out _, out _, out _) && state.RequiredContactCount(legacy) == 0,
            "Legacy damage redistribution retains its existing policy.");
        Console.WriteLine("PASS: RAGE charge slot routing, VFX policy, 64-bit damage, milestones and snapshot metadata.");
    }
}
