using System;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static void StandbyContract()
    {
        foreach (string id in new[] { "", "gpu1", "gpu2", "A_9-x", new string('x', 32) })
        {
            Check(BomRendererSession.ValidId(id), "Valid stable renderer ID rejected.");
            var auth = BomRendererSession.Auth("fixture", id);
            Check(auth["clientType"] == "UNITY_RENDERER" && auth["serviceToken"] == "fixture",
                "Existing socket authentication changed.");
            Check(id == "" ? !auth.ContainsKey("rendererId") : auth["rendererId"] == id,
                "Renderer ID auth/legacy omission failed.");
            Check(BomRendererSession.PublisherIdentity(id) == "unity-bom-arena-live" +
                (id == "" ? "" : "-" + id), "Publisher identity mismatch.");
        }
        foreach (string id in new[] { "bad id", "x\n", "gpu/1", "á", "$gpu", new string('x', 33) })
        {
            Check(!BomRendererSession.ValidId(id), "Invalid renderer ID accepted.");
            bool rejected = false;
            try { BomRendererSession.Auth("fixture", id); }
            catch (ArgumentException) { rejected = true; }
            Check(rejected, "Invalid ID must fail closed.");
        }
        var session = new BomRendererSession();
        object socket = new object(), source = new object();
        Check(!session.Heartbeat(10, 600, source, out _), "Heartbeat sent before subscription.");
        session.Connection(socket, true, 10, 600, source);
        session.Role("OTHER");
        Check(!session.IsPrimary, "Standby incorrectly promoted.");
        Check(!session.Heartbeat(10.99, 658, source, out _), "Heartbeat emitted too early.");
        Check(session.Heartbeat(11, 658, source, out double fps) && fps == 58,
            "Standby heartbeat must use actual submission delta.");
        Check(!session.Heartbeat(11, 658, source, out _), "Duplicate heartbeat at same time.");
        int standbyEpoch = session.Epoch;
        Check(!session.CanEmit(standbyEpoch), "Standby emitted animation signal.");
        // Milestones are consumed by the existing animation timeline in either role.
        int next = 0, sent = 0;
        for (int milestone = 1; milestone <= 4; milestone++)
        {
            if (milestone == 3) session.Role("YOU");
            next++;
            if (session.CanEmit(session.Epoch)) sent++;
        }
        Check(next == 4 && sent == 2, "Promotion must emit only future animation milestones.");
        Check(!session.CanEmit(standbyEpoch), "Queued pre-promotion milestone replayed.");
        int primaryEpoch = session.Epoch;
        session.Role("OTHER");
        Check(!session.CanEmit(primaryEpoch) && session.Subscribed, "Demotion stopped subscription or emitted.");
        session.Role("YOU");
        Check(!session.CanEmit(primaryEpoch), "Demotion/promotion replayed stale queued signals.");
        Check(session.Heartbeat(12, 716, source, out fps) && fps == 58,
            "Promotion incorrectly reset heartbeat.");
        Check(session.Heartbeat(13, 716, source, out fps) && fps == 0,
            "Stalled stream reported target FPS.");
        session.Connection(null, false, 13, 716, source);
        Check(!session.IsPrimary && !session.Heartbeat(14, 716, source, out _),
            "Disconnected renderer kept lease/heartbeat.");
        session.Connection(socket, true, 14, 716, source);
        session.Role("OTHER");
        Check(session.Heartbeat(15, 775, source, out fps) && fps == 59,
            "Reconnect did not restart one measured heartbeat window.");
        session.Connection(socket, true, 15.2, 786, source);
        Check(!session.Heartbeat(15.9, 827, source, out _), "Resubscription duplicated heartbeat loop.");
        Check(session.Heartbeat(16, 20, new object(), out fps) && fps == 0,
            "New capture source produced invalid FPS across counter reset.");
        session.Connection(new object(), true, 16, 20, source);
        Check(!session.IsPrimary, "New transport inherited an old primary lease.");
        Check(BomRendererSession.SameAction("m", "a", "m", "a"), "Same action was not preserved.");
        Check(!BomRendererSession.SameAction("m", "a", "m", "b"), "Different-action recovery suppressed.");
        Check(!BomRendererSession.SameAction("m", "a", "n", "a"), "Cross-match action reused.");
        Check(!BomRendererSession.SameAction("m", null, "m", null), "Missing action treated as playing.");
        var state = new BomBattleState();
        state.Reset("m", 100);
        var plan = Build(4, 20);
        state.BeginDistributedAction("a", "B", plan);
        state.PresentDistributedHit("a", 1);
        long before = state.Display("B").hp;
        state.ContinuingSnapshot(JObject.Parse("{\"matchId\":\"m\",\"renderer\":\"YOU\",\"turnNo\":3}"));
        Check(state.Display("B").hp == before && state.TurnNo == 3, "Promotion discarded distributed damage.");
        state.PresentDistributedHit("a", 2);
        Check(state.Display("B").hp < before, "Current action stopped progressing after promotion.");
        state.ContinuingSnapshot(JObject.Parse("{\"matchId\":\"m\",\"sides\":{\"A\":{\"shownHp\":80}}}"));
        Check(state.A.Hp == 80, "Same-action snapshot ignored authoritative bars.");
    }
}
