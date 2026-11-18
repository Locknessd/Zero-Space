using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static void SlotContract()
    {
        int[] expected = { 3, 1, 6, 8, 5, 2, 0, 9, 4, 7 };
        for (int slot = 0; slot < 10; slot++)
        {
            Check(BomWeaponProtocol.TryRead(new JObject { ["slot"] = slot }, true, out var pool, out _) &&
                (int)pool == expected[slot], "Every BE slot maps to its intended weapon pool.");
        }
        Check(BomWeaponProtocol.TryRead(new JObject { ["slot"] = 6, ["weaponId"] = 6 }, true,
            out var unarmed, out _) && unarmed == BomWeaponId.None, "Slot 6 stays unarmed despite a wire-ID clash.");
        Check(BomWeaponProtocol.TryRead(new JObject { ["slot"] = 7, ["weaponId"] = 7 }, true,
            out var greatsword, out _) && greatsword == BomWeaponId.ExecutionGreatsword,
            "Slot 7 uses the separate GreatSword_Animset pack.");
        Check(BomWeaponProtocol.TryRead(new JObject { ["weaponId"] = 6 }, true, out var spear, out _) &&
            spear == BomWeaponId.Spear, "An explicit wire ID still works when BE sends no slot.");
        Check(!BomWeaponProtocol.TryRead(new JObject { ["slot"] = 10, ["weaponId"] = 0 }, true, out _, out _),
            "An invalid BE slot cannot silently select another weapon.");
        Check(!BomWeaponProtocol.TryRead(new JObject { ["slot"] = 6.5 }, true, out _, out _),
            "Fractional slots are rejected.");
        var pools = BomWeaponProtocol.Defaults();
        Check(pools.Single(p => p.weaponId == BomWeaponId.ExecutionGreatsword).animations.All(
            name => name.StartsWith("Frank_GreatSword_Attack_", StringComparison.Ordinal)),
            "Execution-pack actions are kept separate from the Frank Heavy_6 action.");
        Check(pools.Single(p => p.weaponId == BomWeaponId.FrankGreatsword).animations.SequenceEqual(
            new[] { "Heavy_6" }), "Slot 8 retains the Frank-pack greatsword.");
        string previous = null;
        var random = new Random(33);
        var combo = pools.Single(p => p.weaponId == BomWeaponId.GunSword).animations;
        for (int i = 0; i < 20; i++)
        {
            int choice = BomWeaponProtocol.Choose(combo, previous, random);
            Check(combo[choice] != previous, "Weapon variants avoid immediately repeating.");
            previous = combo[choice];
        }
    }

    private static void StateContract()
    {
        var state = State();
        state.Snapshot(new JObject {
            ["matchId"] = "match", ["maxHp"] = 1000,
            ["shownHp"] = new JObject { ["A"] = 800, ["B"] = 600 },
            ["shownBlock"] = new JObject { ["A"] = 30, ["B"] = 40 }
        });
        Check(state.Display("A") == (800L, 30L) && state.Display("B") == (600L, 40L),
            "Compact shownHp/shownBlock snapshots reconstruct the HUD.");
        state.ApplyState(new JObject {
            ["matchId"] = "match", ["turnNo"] = 4,
            ["sides"] = new JObject { ["B"] = new JObject {
                ["hp"] = 1, ["block"] = 1, ["rescuesLeft"] = 2,
                ["ultimate"] = new JObject { ["energy"] = 70, ["threshold"] = 100, ["level"] = 3 },
                ["status"] = new JObject { ["effects"] = new JArray(new JObject {
                    ["kind"] = "BURN", ["fromTurn"] = 3, ["untilTurn"] = 6
                }) }
            } }
        });
        Check(state.Display("B") == (600L, 40L), "Periodic real HP/Block cannot override the displayed values.");
        Check(state.B.Energy == 70 && state.B.Level == 3 && state.B.Rescues == 2 && state.TurnNo == 4,
            "Periodic state updates Ultimate, rescues, status and turn.");
        Check(BomEffectPresentation.Summary(state.B.Status, 4).Contains("BURN(2)"),
            "Status text uses server turn expiry.");
        Check(!BomEffectPresentation.Active(state.B.Status, 7).Any(), "Expired layers are hidden.");
        state.ApplyState(new JObject {
            ["matchId"] = "match", ["sides"] = new JObject { ["B"] = new JObject { ["status"] = null } }
        });
        Check(!state.B.Status.HasValues, "An empty server status clears stale effects.");
        state.BeginDistributedAction("finish", "B", Build(9, 500));
        state.PresentDistributedHit("finish", 2);
        state.B.Condition = "DYING";
        state.DyingDeadline = 5000;
        state.CompleteMatch(new JObject { ["hp"] = new JObject { ["A"] = 65500, ["B"] = 0 } });
        Check(state.Display("B").hp == 0 && state.B.Hp == 0, "MATCH_ENDED settles the exact server result.");
        Check(state.B.Condition == "" && state.DyingDeadline == 0, "A terminal/cancelled match clears dying state.");
        state.Reset("next", 300000);
        Check(state.Display("A").hp == 300000 && state.Display("B").hp == 300000 && state.B.Rescues == 3,
            "The next match resets HP, prediction, effects and rescues.");
        Check(state.A.Condition == "" && state.B.Condition == "", "Zero HP alone never declares KO in the model.");
    }

    private static JObject Envelope(string match, int sequence, string type = "ACTION_STARTED") => new JObject {
        ["matchId"] = match, ["sequence"] = sequence, ["eventId"] = match + ":" + sequence,
        ["eventType"] = type, ["payload"] = new JObject()
    };

    private static void InboxContract()
    {
        var inbox = new BomEventInbox();
        inbox.Checkpoint(new JObject { ["matchId"] = "old", ["latestSequence"] = 5 });
        inbox.Receive(Envelope("old", 4));
        var received = new List<long>();
        Check(!inbox.TryDispatch(e => received.Add(e.Value<long>("sequence"))), "Snapshot history is not replayed.");
        inbox.Receive(Envelope("old", 7));
        Check(inbox.NeedsReplay, "An event gap requests resync.");
        inbox.Receive(Envelope("old", 6));
        while (inbox.TryDispatch(e => received.Add(e.Value<long>("sequence")))) { }
        Check(received.SequenceEqual(new long[] { 6, 7 }), "Out-of-order events dispatch contiguously.");
        Check(!inbox.Checkpoint(new JObject { ["matchId"] = "old", ["latestSequence"] = 5 }) &&
            inbox.Sequence == 7, "A delayed snapshot cannot roll a live match back.");
        inbox.Receive(Envelope("old", 7));
        Check(!inbox.TryDispatch(_ => { }), "Duplicate events cannot replay an attack.");
        inbox.Receive(Envelope("new", 1, "MATCH_CREATED"));
        Check(inbox.TryDispatch(_ => { }) && inbox.MatchId == "new", "New matches switch without a scene restart.");
        inbox.Receive(Envelope("old", 1, "MATCH_CREATED"));
        Check(inbox.MatchId == "new" && !inbox.TryDispatch(_ => { }), "A stale old match cannot replace the live one.");
        Check(!inbox.Checkpoint(new JObject { ["matchId"] = "old", ["latestSequence"] = 100 }) &&
            inbox.MatchId == "new", "A stale old snapshot cannot resurrect a retired match.");
    }
}
