using System;
using System.Linq;
using Newtonsoft.Json.Linq;

internal static partial class Program
{
    private static BomBattleState State(long hp = 1000, long block = 300)
    {
        var state = new BomBattleState();
        state.Reset("match", hp);
        state.B.Block = block;
        return state;
    }

    private static void Ack(BomBattleState state, string id, int index, long hp, long block = 0)
    {
        state.ConfirmHit(new JObject {
            ["actionId"] = id, ["target"] = "B", ["hitIndex"] = index,
            ["shownHp"] = hp, ["shownBlock"] = block
        });
    }

    private static void Reconciliation()
    {
        var state = State();
        var plan = Build(9, 900);
        state.BeginDistributedAction("late", "B", plan);
        for (int i = 1; i <= 9; i++)
        {
            state.PresentDistributedHit("late", i);
            Check(state.Display("B").hp == 1000 - 100 * i, "HP changes at each visual contact before ACK.");
        }
        state.EndDistributedAction("late");
        Check(state.Display("B").hp == 100, "Finishing the animation retains unacknowledged presentation.");
        Ack(state, "late", 1, 100);
        Check(state.Display("B").hp == 100, "Late ACK never applies damage twice.");
        Ack(state, "late", 1, 0);
        Check(state.Display("B").hp == 100, "Duplicate ACK does not overwrite completed bars.");

        state = State();
        state.BeginDistributedAction("early", "B", plan);
        state.PresentDistributedHit("early", 2);
        Ack(state, "early", 1, 100);
        Check(state.Display("B").hp == 800, "An early full server ACK cannot jump ahead of visual contacts.");
        state.PresentDistributedHit("early", 2);
        Check(state.Display("B").hp == 800, "Repeated visual contact does not duplicate damage.");
        state.PresentDistributedHit("early", 9);
        Check(state.Display("B").hp == 100, "Early ACK converges at the last visual contact.");

        state = State();
        state.BeginDistributedAction("capped-heal", "B", plan);
        state.PresentDistributedHit("capped-heal", 1);
        Ack(state, "capped-heal", 1, 100);
        state.SetBars("B", new JObject { ["shownHp"] = 1000 });
        Check(state.Display("B").hp == 1000, "A capped server heal cannot display HP above MaxHp.");
        state.PresentDistributedHit("capped-heal", 9);
        Check(state.Display("B").hp == 1000, "Capped healing converges to the authoritative total.");

        state = State();
        var healing = Build(3, new JArray(
            new JObject { ["hpLoss"] = 100, ["blockLoss"] = 50 },
            new JObject { ["hpLoss"] = 500, ["blockLoss"] = 10 }));
        state.BeginDistributedAction("heal", "B", healing);
        state.PresentDistributedHit("heal", 1);
        Ack(state, "heal", 1, 900, 250);
        Check(state.Display("B") == (800L, 280L), "Uneven server hit weights do not distort even local damage.");
        state.SetBars("B", new JObject { ["shownHp"] = 950, ["shownBlock"] = 290 });
        Check(state.Display("B") == (850L, 320L), "Concurrent heal and shield grants remain visible.");
        state.PresentDistributedHit("heal", 2);
        Ack(state, "heal", 2, 450, 280);
        Check(state.Display("B") == (650L, 300L), "Final server ACK retains the last unshown damage portion.");
        state.PresentDistributedHit("heal", 3);
        Check(state.Display("B") == (450L, 280L), "HP and Block reconcile after concurrent events.");
        Ack(state, "heal", 1, 900, 250);
        Check(state.Display("B") == (450L, 280L), "An older ACK cannot roll the HUD back.");

        state = State();
        state.BeginDistributedAction("abort", "B", plan);
        state.PresentDistributedHit("abort", 2);
        Ack(state, "abort", 1, 100);
        state.EndDistributedAction("abort");
        Check(state.Display("B").hp == 100, "Timeout/interruption restores authoritative HP.");
        state.PresentDistributedHit("abort", 9);
        Check(state.Display("B").hp == 100, "Interrupted actions cannot apply more visual damage.");
        state.Reset("new-match", 2000);
        Check(state.Display("B").hp == 2000, "A new match clears action offsets.");

        state = State();
        state.BeginDistributedAction("correction", "B", plan);
        state.PresentDistributedHit("correction", 9);
        Ack(state, "correction", 1, 80);
        Check(state.Display("B").hp == 80, "The final authoritative value wins if the BE corrects totals.");

        state = State();
        state.BeginDistributedAction("pending-snapshot", "B", plan);
        state.PresentDistributedHit("pending-snapshot", 3);
        state.Snapshot(new JObject {
            ["matchId"] = "match", ["maxHp"] = 1000,
            ["sides"] = new JObject { ["B"] = new JObject { ["shownHp"] = 700, ["shownBlock"] = 40 } }
        });
        Check(state.Display("B") == (700L, 40L), "Reconnect snapshot clears local redistribution without replay.");
        state.ApplyState(new JObject {
            ["matchId"] = "match", ["sides"] = new JObject { ["B"] = new JObject { ["hp"] = 1 } }
        });
        Check(state.Display("B").hp == 700, "Periodic combat state still cannot replace presented HP.");

        state = State();
        state.PredictHit("legacy", "B", new JObject { ["hitIndex"] = 1, ["hpLoss"] = 100 });
        state.PredictHit("legacy", "B", new JObject { ["hitIndex"] = 2, ["hpLoss"] = 200 });
        Ack(state, "legacy", 1, 900);
        Check(state.Display("B").hp == 700, "Legacy reconciliation retains later unacknowledged hits.");
    }

    private static void AllAcknowledgementRatios()
    {
        for (int server = 1; server <= 9; server++)
        for (int visual = 1; visual <= 9; visual++)
        {
            var plan = Build(visual, Enumerable.Range(1, server).Select(i => i * 7L).ToArray());
            var state = State(10000);
            state.BeginDistributedAction("ratios", "B", plan);
            int confirmed = 0;
            for (int i = 1; i <= visual; i++)
            {
                state.PresentDistributedHit("ratios", i);
                int through = plan.ServerHitsThroughVisual(i);
                for (int hit = confirmed + 1; hit <= through; hit++)
                {
                    Ack(state, "ratios", hit, 10000 - plan.ServerHp(hit));
                    Check(state.Display("B").hp == 10000 - plan.PresentedHp(i),
                        "Every intermediate ACK preserves the authored visual cadence.");
                }
                confirmed = through;
                Check(state.Display("B").hp == 10000 - plan.PresentedHp(i), "Every count ratio conserves damage.");
            }
        }
    }
}
