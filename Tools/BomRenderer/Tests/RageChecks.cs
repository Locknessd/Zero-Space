using System.Linq;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static void RageContract()
    {
        var state = new BomBattleState();
        var snapshot = JObject.Parse(@"{
            'matchId':'rage', 'rules':'RAGE', 'maxHp':1000000,
            'sides':{
                'A':{'hp':1000000,'shownHp':900000,'shownBlock':123,
                    'ultimate':{'energy':6,'threshold':12},'status':{'BLIND':2}},
                'B':{'hp':1000000,'shownHp':800000,'ultimate':{'energy':0,'threshold':12}}
            }}");
        state.Snapshot(snapshot);
        Check(state.IsRage && state.MaxHp == 1000000 && state.Display("A").hp == 900000,
            "RAGE reads authoritative centi HP and maximum.");
        Check(state.Display("A").hp / 100 == 9000 && state.MaxHp / 100 == 10000,
            "Centi presentation retains production 10,000 HP without a fixed maximum.");
        Check(state.Display("A").block == 0 && !state.A.Status.HasValues,
            "RAGE suppresses stale block and status values in snapshots.");
        Check(state.A.Energy == 6 && state.A.Threshold == 12 && !state.A.UltimateReady,
            "Ticket threshold comes from snapshot, not a hardcoded ten.");
        state.SkillUsed(JObject.Parse("{'side':'A','kind':'ATTACK','slot':null,'energy':7,'threshold':12}"));
        Check(state.A.Energy == 7 && state.A.Threshold == 12, "Ticket HUD updates from SKILL_USED.");
        state.SkillUsed(JObject.Parse("{'side':'A','kind':'HEAL','energy':0,'threshold':10}"));
        Check(state.A.Energy == 7 && state.A.Threshold == 12, "Non-ATTACK contributions do not reset tickets.");
        state.SetUltimate("A", JObject.Parse("{'energy':12,'batch':10000}"), true);
        Check(state.A.UltimateReady && state.A.Threshold == 12, "READY keeps the known server threshold.");
        var ultimate = JObject.Parse("{'kind':'ULTIMATE','actor':'A','slot':null,'finalOfTurn':false}");
        state.ActionStarted(ultimate);
        Check(state.A.Energy == 0 && !state.A.UltimateReady && state.A.Threshold == 12,
            "Ultimate consumes tickets and aura without discarding threshold.");
        Check(!BomBattleState.IsOrdinaryAttack(ultimate) && BomBattleState.HoldBetweenActions(ultimate),
            "Null-slot Ultimate is distinct from the ordinary attack and holds between actions.");
        var attack = JObject.Parse("{'kind':'ATTACK','actor':'A','slot':null,'finalOfTurn':true}");
        Check(BomBattleState.IsOrdinaryAttack(attack) && !BomBattleState.HoldBetweenActions(attack),
            "Null-slot ATTACK routes to the separate ordinary pool.");
        attack["slot"] = 6;
        Check(!BomBattleState.IsOrdinaryAttack(attack), "Legacy slot six is not a RAGE ordinary attack.");
        attack["slot"] = null;
        attack["weaponId"] = 2;
        Check(!BomBattleState.IsOrdinaryAttack(attack), "Explicit weapon IDs retain legacy weapon routing.");
        state.SetBars("A", JObject.Parse("{'shownHp':700000,'shownBlock':999,'status':{'BLEED':4}}"));
        Check(state.A.Hp == 700000 && state.A.Block == 0 && !state.A.Status.HasValues,
            "RAGE authoritative hits cannot reintroduce block or status.");
        foreach (string name in new[] { "EFFECT_APPLIED", "EFFECT_TICK", "ENERGY_DRAINED", "BLOCK_ADDED",
            "AUTO_HIT_ADDED", "SLOT_LOCKED" })
            Check(BomBattleState.RetiredRageEvent(name), "Retired event ignored: " + name);
        Check(!BomBattleState.RetiredRageEvent("HEAL_APPLIED"), "Healing remains enabled.");
        snapshot["sides"]["A"]["ultimate"]["energy"] = 12;
        state.ContinuingSnapshot(snapshot);
        Check(state.A.UltimateReady && state.Display("A").block == 0,
            "Same-action snapshot updates tickets and aura without non-RAGE bars.");
        var unknown = new BomBattleState();
        unknown.Snapshot(JObject.Parse("{'matchId':'new','rules':'RAGE','sides':{'A':{'hp':12345}}}"));
        Check(unknown.MaxHp == 0 && unknown.A.Threshold == 0 && unknown.Display("A").hp == 12345,
            "Missing configuration stays unknown instead of inventing HP or threshold.");
        state.Reset("next", 750000, "RAGE");
        Check(state.MaxHp == 750000 && state.A.Energy == 0 && !state.A.UltimateReady,
            "Sequential matches clear ticket/aura state and respect a changed maximum.");
        state.Snapshot(JObject.Parse("{'matchId':'legacy','maxHp':1000,'sides':{'A':{'shownBlock':20}}}"));
        Check(!state.IsRage && state.Display("A").block == 20, "Legacy SLOTS block remains supported.");
        var none = BomWeaponProtocol.Defaults().Single(p => (int)p.weaponId == 0).animations;
        Check(none.Contains("KickGroin_Sequence1") && none.Contains("KickGroin_Sequence2") &&
            !none.Any(id => id.StartsWith("Vol10_CmnAtemi")), "Unarmed defaults replace the three retired pairs.");
    }
}
