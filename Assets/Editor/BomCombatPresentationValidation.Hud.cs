using System;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        private static void CheckCombatHud(BomCombatPresentationSettings style)
        {
            using var preview = new Preview();
            var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
            var state = (BomBattleState)typeof(GameManager).GetField("_bom",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(game);
            state.Reset("hud-one", 1000000, "RAGE");
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            hud.Initialize(game, game.uiManager, state);
            hud.ObserveMatchStart(state.MatchId, false);
            hud.SetNotice("");
            hud.Refresh();
            var a = hud.ApprovedView.HealthBar(0);
            var b = hud.ApprovedView.HealthBar(1);
            CheckCombat(!a.FillFromRight && b.FillFromRight, "mirrored A/B damage direction");
            CheckCombat(a.Motion.Main == 1 && b.Motion.Main == 1, "new match bars initialize full");
            CheckCombat(game.battleSfx.bank.FindGroup("ko_impact")?.output &&
                game.battleSfx.bank.FindGroup("heavy_swing")?.output, "KO sounds retain existing mixer routing");
            CaptureCombatHud(game, hud, "normal");
            var action = JObject.Parse("{'actionId':'three','target':'B','hitTimeline':" +
                "[{'hpLoss':120000,'blockLoss':0,'miss':false}]}");
            CheckCombat(BomDamagePlan.TryCreate(action, 3, out var plan, out _), "existing damage plan accepted");
            state.BeginDistributedAction("three", "B", plan);
            for (int i = 1; i <= 3; i++)
            {
                long before = state.Display("B").hp;
                state.PresentDistributedHit("three", i);
                hud.Refresh();
                long loss = before - state.Display("B").hp;
                hud.PresentContact("three", i, "B", loss, false);
                CheckCombat(loss == 40000, "authoritative total divided at existing contacts");
            }
            var numbers = (BomDamageNumbers)typeof(BomArenaHud).GetField("damageNumbers",
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud);
            numbers.Advance(0);
            CheckCombat(hud.ActiveDamageNumbers == 3, "independent pooled multi-hit damage numbers");
            hud.PresentContact("three", 3, "B", 40000, true);
            numbers.Advance(0);
            CheckCombat(hud.ActiveDamageNumbers == 3, "duplicate backend contact has no new popup");
            b.Advance(.07f, 1);
            CheckCombat(b.Face.localScale.y > 1 && a.Face.localScale == Vector3.one,
                "localized hit punch preserves opponent layout");
            CaptureCombatHud(game, hud, "damage");
            CheckCombat(!hud.Cinematic.IsVisible, "visual HP loss cannot trigger KO");
            hud.PresentContact("blocked", 1, "A", 0, false);
            numbers.Advance(0);
            CheckCombat(hud.ActiveDamageNumbers == 3, "blocked / zero damage has no fake HP popup");
            state.ConfirmHit(JObject.Parse("{'actionId':'three','target':'B','hitIndex':1,'shownHp':880000}"));
            hud.Refresh();
            CheckCombat(b.Motion.Health == 880000, "server acknowledgment does not deduct damage twice");
            hud.SynchronizeCombatPresentation(state.MatchId);
            hud.Refresh();
            CheckCombat(b.Motion.Main == .88f && b.Motion.Trail == .88f && hud.ActiveDamageNumbers == 0,
                "snapshot correction cancels trails / popups without damage effects");
            state.SetBars("B", new JObject { ["shownHp"] = 75000 });
            hud.SynchronizeCombatPresentation(state.MatchId);
            hud.Refresh();
            CaptureCombatHud(game, hud, "critical");
            BenchmarkCombatHud(hud);
            foreach (string winningSide in new[] { "A", "B" })
            {
                state.Reset("ko-" + winningSide, 1000000, "RAGE");
                hud.ObserveMatchStart(state.MatchId, false);
                state.SetBars(winningSide == "A" ? "B" : "A", new JObject { ["shownHp"] = 0 });
                hud.Refresh();
                CheckCombat(!hud.Cinematic.IsVisible, "zero HP alone cannot authorize KO");
                var end = new JObject { ["winner"] = winningSide, ["reason"] = "KO" };
                int shown = hud.Cinematic.ShowCount;
                hud.PresentMatchResult(state.MatchId, end, true);
                CheckCombat(hud.Cinematic.IsVisible && hud.Cinematic.ShowCount == shown + 1,
                    "server KO starts either winner exactly once");
                hud.PresentMatchResult(state.MatchId, end, true);
                hud.SynchronizeCombatPresentation(state.MatchId);
                hud.PresentMatchResult(state.MatchId, end, false);
                CheckCombat(hud.Cinematic.IsVisible && hud.Cinematic.ShowCount == shown + 1,
                    "duplicate end / promotion snapshot retain active KO without restart");
                hud.Cinematic.RenderAt(.8f);
                if (winningSide == "A") CaptureCombatHud(game, hud, "ko");
                float scale = Time.timeScale;
                hud.Cinematic.Advance(hud.Cinematic.TotalSeconds + 1);
                CheckCombat(!hud.Cinematic.IsVisible && Time.timeScale == scale,
                    "KO exit restores overlay without touching game clock");
            }
            state.Reset("late-ended", 1000000, "RAGE");
            hud.ObserveMatchStart(state.MatchId, false);
            hud.PresentMatchResult(state.MatchId, new JObject { ["winner"] = "A", ["reason"] = "KO" }, false);
            CheckCombat(!hud.Cinematic.IsVisible, "late join ended match skips cinematic history");
            foreach (string reason in new[] { "TIMEOUT", "DRAW", "CANCELLED" })
            {
                state.Reset("non-ko-" + reason, 1000000, "RAGE");
                hud.ObserveMatchStart(state.MatchId, false);
                hud.PresentMatchResult(state.MatchId, new JObject { ["winner"] = "A", ["reason"] = reason }, true);
                CheckCombat(!hud.Cinematic.IsVisible, "HUD does not show KO for " + reason);
            }
            bool accents = style.cinematicFx;
            try
            {
                style.cinematicFx = false;
                hud.Cinematic.Play("FIGHTER B WINS", null);
                hud.Cinematic.RenderAt(.8f);
                CheckCombat(hud.Cinematic.IsVisible, "essential KO remains enabled at CPU-friendly quality");
            }
            finally
            {
                style.cinematicFx = accents;
                hud.Cinematic.Cancel();
            }
            state.Reset("another", 1234500, "RAGE");
            hud.ObserveMatchStart(state.MatchId, false);
            hud.Refresh();
            CheckCombat(a.Motion.Health == 1234500 && a.Motion.Main == 1 && !hud.Cinematic.IsVisible,
                "next match restores maximum, bars and KO overlay");
            combatReport.AppendLine("GPU previews: normal / damage / critical / KO at 1080p, 720p and 480p.");
        }

        private static void BenchmarkCombatHud(BomArenaHud hud)
        {
            const int count = 2048;
            var samples = new double[count];
            for (int i = 0; i < 256; i++) hud.ApprovedView.Animate(i / 60f, 1f / 60);
            long allocated = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++)
            {
                long began = System.Diagnostics.Stopwatch.GetTimestamp();
                hud.ApprovedView.Animate(i / 60f, 1f / 60);
                samples[i] = (System.Diagnostics.Stopwatch.GetTimestamp() - began) *
                    1000.0 / System.Diagnostics.Stopwatch.Frequency;
            }
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Array.Sort(samples);
            combatReport.Append(FormattableString.Invariant(
                $"Editor warmed HUD-update microbenchmark (not frame/render FPS): GC={bytes}B/{count} updates; "));
            combatReport.Append(FormattableString.Invariant(
                $"p50={samples[count / 2]:F4}ms p95={samples[(int)(count * .95)]:F4}ms "));
            combatReport.AppendLine(FormattableString.Invariant(
                $"p99={samples[(int)(count * .99)]:F4}ms. Canvas/GPU/stream work is not included."));
            CheckCombat(bytes <= 256, "no steady-state managed allocation in new HUD animation path");
        }
    }
}
