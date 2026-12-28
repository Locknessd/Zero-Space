using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using FrankRetarget;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        private const string FinisherReview = "Temp/FrankRetarget/FinishingMotion/";
        private static int finishingChecks;
        private static readonly StringBuilder finishingReport = new StringBuilder();

        [MenuItem("Tools/Battle/Combat HUD/Validate KO Hit-stop and Slow Motion")]
        public static void ValidateFinishingMotion()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Use Edit Mode; isolated pair evaluation never connects to BE.");
            Directory.CreateDirectory(FinisherReview);
            finishingChecks = 0;
            finishingReport.Clear();
            CheckFinishingEnvelope();
            using var preview = new Preview();
            var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            var state = (BomBattleState)typeof(GameManager).GetField("_bom", PrivateGame).GetValue(game);
            state.Reset("offline-finisher", 1000000, "RAGE");
            hud.Initialize(game, game.uiManager, state);
            typeof(GameManager).GetField("_bomHud", PrivateGame).SetValue(game, hud);
            hud.ObserveMatchStart(state.MatchId, false);
            hud.SetNotice("");
            var feedback = game.GetComponent<BattleImpactFeedback>();
            CheckFinish(feedback && game.battleVfx, "existing impact feedback and VFX player exist");
            feedback.vfx = game.battleVfx;
            feedback.Bind();
            var method = typeof(GameManager).GetMethod("PresentBomFinishingMotion", PrivateGame);
            float globalScale = Time.timeScale;
            foreach (var source in preview.Fighters)
            {
                var target = preview.Fighters.Single(f => f != source);
                foreach (string id in new[] { "SlapFace_Sequence1", "KickGroin_Sequence1", "Light_1" })
                {
                    var move = source.lightCombatMoves.Single(m => m.moveName == id);
                    CheckFinishingPair(game, hud, source, target, move, feedback, method);
                }
            }
            CheckFinish(Time.timeScale == globalScale, "global game/network/audio clock never changed");
            CheckFinish(!hud.Cinematic.IsVisible, "zero HP finisher never invents authoritative KO text");
            finishingReport.AppendLine("PASS: " + finishingChecks + " envelope / real pair / deadline / dedup assertions.");
            finishingReport.AppendLine("PENDING: live BE deadline/KO timing, Windows/Linux Player and FE combat review.");
            File.WriteAllText(FinisherReview + "validation.txt", finishingReport.ToString());
            Debug.Log(finishingReport.ToString());
        }

        private const BindingFlags PrivateGame = BindingFlags.Instance | BindingFlags.NonPublic;

        private static void CheckFinish(bool condition, string name)
        {
            if (!condition) throw new InvalidOperationException("Finishing motion: " + name);
            finishingChecks++;
        }

        private static void CheckFinishingEnvelope()
        {
            var clock = new BomFinishingMotion();
            CheckFinish(clock.Begin(.16f, 1.15f, .25f, .22f, 3), "full envelope starts");
            CheckFinish(clock.Rate == 0 && clock.Holding, "hold begins exactly at contact");
            clock.Advance(.15f);
            CheckFinish(clock.Rate == 0, "freeze survives the first beat");
            clock.Advance(.02f);
            CheckFinish(!clock.Holding && Mathf.Abs(clock.Rate - .22f) < .001f, "hold releases into 22% motion");
            clock.Advance(1.2f);
            CheckFinish(clock.Rate > .22f && clock.Rate < 1, "smooth recovery rather than a speed snap");
            clock.Advance(1);
            CheckFinish(!clock.Active && clock.Rate == 1, "rate restores");
            foreach (float budget in new[] { .12f, .2f, .7f, 1.5f, 3 })
            {
                CheckFinish(clock.Begin(.16f, 1.15f, .25f, .22f, budget) && clock.Duration <= budget + .0001f,
                    "complete real-time envelope fits deadline budget");
                clock.Advance(budget + .001f);
                CheckFinish(!clock.Active, "tight-budget envelope cannot run past its allowance");
            }
            CheckFinish(!clock.Begin(.16f, 1, .25f, .22f, .1f), "no useful slack: skip cosmetic delay");
            CheckFinish(!clock.Begin(.16f, 1, .25f, float.NaN, 3), "nonfinite configuration fails safely");
            clock.Begin(.16f, 1, .25f, .22f, 3);
            clock.Reset();
            CheckFinish(clock.Rate == 1 && !clock.Active, "interruption/reset releases local clock");
        }

        private static void CheckFinishingPair(GameManager game, BomArenaHud hud, CharacterCombat source,
            CharacterCombat target, CombatTripletData move, BattleImpactFeedback feedback, MethodInfo begin)
        {
            source.battleVfx = game.battleVfx;
            PositionPair(source, target, move);
            CheckFinish(source.ExecuteAttack(move, target, false), "real pair starts " + source.name + "/" + move.moveName);
            var pair = source.SourcePlayback;
            float contact = BattleHitDamageSequence.ContactTimes(game.battleVfx.timeline.FindMove(move), pair.Duration).Last();
            int contacts = 0;
            bool contactReached = false;
            Action<FrankBattlePairPlayback, float> marker = (p, seconds) =>
            {
                if (contactReached || seconds < contact) return;
                contactReached = true;
                contacts++;
                var action = new JObject { ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 30000 };
                begin.Invoke(game, new object[] { action, pair, move, 100L, 0L, 1, 1 });
            };
            pair.TimelineAdvanced += marker;
            try
            {
                var tight = new JObject { ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 20 };
                begin.Invoke(game, new object[] { tight, pair, move, 100L, 0L, 1, 2 });
                CheckFinish(!feedback.BomFinisherActive, "intermediate hit cannot request finishing slow motion");
                pair.AdvanceTo(contact);
                CheckFinish(feedback.BomFinisherHolding && pair.PresentationRate == 0, "participant clock freezes at contact");
                float heldTime = pair.SampleTime;
                Vector3 heldHand = source.Animator.GetBoneTransform(HumanBodyBones.RightHand).position;
                pair.AdvanceTo(heldTime + pair.PresentationRate / 60);
                CheckFinish(pair.SampleTime == heldTime && source.Animator.GetBoneTransform(
                    HumanBodyBones.RightHand).position == heldHand, "held character pose remains identical");
                CheckFinish(!feedback.BeginBomFinisher(pair, hud.CombatSettings, 3), "promotion/duplicate cannot restart hold");
                int requested = feedback.BomFinisherCount;
                feedback.AdvanceFeedback(.17f);
                float rate = pair.PresentationRate;
                pair.AdvanceTo(pair.SampleTime + .1f * rate);
                CheckFinish(rate > 0 && rate <= .221f && pair.SampleTime > heldTime && pair.SampleTime < heldTime + .03f,
                    "follow-through advances at slow rate");
                CheckFinish(contacts == 1 && requested == feedback.BomFinisherCount, "contact milestone is not replayed");
                string actor = source == game.leftCombat ? "A" : "B";
                var active = new JObject { ["actor"] = actor,
                    ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 30000 };
                typeof(GameManager).GetField("_bomAction", PrivateGame).SetValue(game, active);
                var result = new JObject { ["winner"] = actor, ["reason"] = "KO" };
                var retain = typeof(GameManager).GetMethod("KeepBomKoFollowThrough", PrivateGame);
                CheckFinish((bool)retain.Invoke(game, new object[] { result }), "early confirmed KO retains real follow-through");
                float confirmedAt = pair.SampleTime;
                typeof(GameManager).GetMethod("BomMatchEnded", PrivateGame)
                    .Invoke(game, new object[] { result, true });
                CheckFinish(pair.Playing && pair.SampleTime == confirmedAt && feedback.BomFinisherActive,
                    "server result applies without cancelling or rewinding finishing animation");
                finishingReport.AppendLine(FormattableString.Invariant(
                    $"{source.name}/{move.moveName}: contact={heldTime:F3}s hold=.160s followThroughRate={rate:F3}"));
                feedback.AdvanceFeedback(3);
                CheckFinish(!feedback.BomFinisherActive, "local motion envelope ends");
            }
            finally
            {
                pair.TimelineAdvanced -= marker;
                typeof(GameManager).GetMethod("StopBomAction", PrivateGame).Invoke(game, null);
                hud.Cinematic.Cancel();
                pair.Cancel();
                source.ResetCombat();
                target.ResetCombat();
                feedback.ResetFeedback();
                source.battleVfx = null;
            }
            CheckFinish(!feedback.BomFinisherActive && !feedback.IsHolding, "interruption releases pair hold");
            PositionPair(source, target, move);
            source.battleVfx = game.battleVfx;
            CheckFinish(source.ExecuteAttack(move, target, false), "tight-deadline pair starts");
            pair = source.SourcePlayback;
            try
            {
                var tight = new JObject { ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 20 };
                begin.Invoke(game, new object[] { tight, pair, move, 100L, 0L, 1, 1 });
                CheckFinish(!feedback.BomFinisherActive, "no deadline slack: no added animation delay");
            }
            finally
            {
                pair.Cancel();
                source.ResetCombat();
                target.ResetCombat();
                feedback.ResetFeedback();
                source.battleVfx = null;
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateKoFinishingMotion() => BomRageSetup.ValidateFinishingMotion();
    }
}
