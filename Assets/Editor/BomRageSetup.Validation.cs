using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        [UnityEditor.MenuItem("Tools/Battle/RAGE/Validate RAGE actions and HUD")]
        public static void Validate()
        {
            int checks = 0;
            var report = new StringBuilder("RAGE Editor validation (isolated BattleScene; no BE/LiveKit connection)\n");
            using (var preview = new Preview())
            {
                var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
                var bank = game.battleSfx.bank;
                Require(game.bomUltimateAction == "Rage_Ultimate", "Saved Ultimate registry", ref checks);
                foreach (var fighter in preview.Fighters)
                {
                    var target = preview.Fighters.Single(f => f != fighter);
                    Require(!fighter.lightCombatMoves.Any(m => m != null && Retired.Contains(m.moveName)),
                        "Retired pairs removed on " + fighter.name, ref checks);
                    foreach (string id in game.bomRageAttackActions)
                    {
                        var move = fighter.lightCombatMoves.Single(m => m.moveName == id);
                        if (move.actionDefinition) RequireValid(move, bank);
                        else Require(move.IsValid && move.sourcePair.Valid && bank.FindMove(move) != null,
                            id + " retains its existing native light timeline", ref checks);
                        var times = BattleHitDamageSequence.ContactTimes(bank.FindMove(move), BomAnimationTimeline.Duration(move));
                        Require(times.Length == 1 && GameManager.BomMoveMatchesWeapon(move, BomWeaponId.None),
                            id + " is an unarmed one-contact pair on " + fighter.name, ref checks);
                        PositionPair(fighter, target, move);
                        Require(fighter.ExecuteAttack(move, target, false), id + " native playback starts", ref checks);
                        fighter.SourcePlayback.EvaluateAt(times[0]);
                        Require(float.IsFinite(fighter.Animator.GetBoneTransform(HumanBodyBones.Hips).position.y),
                            id + " finite retarget pose", ref checks);
                        fighter.SourcePlayback.Cancel();
                    }
                    var ultimate = fighter.heavyCombatMoves.Single(m => m.moveName == "Rage_Ultimate");
                    RequireValid(ultimate, bank);
                    var contacts = BattleHitDamageSequence.ContactTimes(bank.FindMove(ultimate),
                        BomAnimationTimeline.Duration(ultimate));
                    Require(contacts.Length == 3, "Three-contact Ultimate on " + fighter.name, ref checks);
                    PositionPair(fighter, target, ultimate);
                    Require(fighter.ExecuteAttack(ultimate, target, false), "Ultimate native playback starts", ref checks);
                    var pair = fighter.SourcePlayback;
                    pair.HoldTerminalPoseOnComplete = true;
                    int completed = 0;
                    int observed = 0;
                    int contactIndex = 0;
                    Action<CharacterCombat, int, bool> finished = (c, index, ok) => { if (ok) completed++; };
                    fighter.SequenceEnded += finished;
                    try
                    {
                        Invoke(pair, "BuildContactTimes", bank.FindMove(ultimate));
                        pair.TimelineAdvanced += (p, seconds) =>
                        {
                            while (contactIndex < contacts.Length && seconds >= contacts[contactIndex])
                            {
                                contactIndex++;
                                observed++;
                            }
                        };
                        pair.AdvanceTo(pair.Duration);
                        Invoke(pair, "LateUpdate");
                        Require(pair.IsTerminalPoseHeld && !pair.Playing && !fighter.IsBusy && !target.IsBusy,
                            "finalOfTurn:false holds both participants after successful completion", ref checks);
                        Require(completed == 1 && observed == 3 && fighter.LastSequenceSucceeded && target.LastSequenceSucceeded,
                            "All three contacts and one completion without recovery", ref checks);
                        var hips = fighter.Animator.GetBoneTransform(HumanBodyBones.Hips);
                        Vector3 held = hips.position;
                        for (int i = 0; i < 3; i++) Invoke(pair, "LateUpdate");
                        Require(Vector3.Distance(hips.position, held) < .001f && completed == 1 && observed == 3,
                            "Held pose is stable, with no replayed contacts/completions", ref checks);
                        pair.Cancel();
                        Require(!pair.IsTerminalPoseHeld, "Cancellation releases held pair", ref checks);
                        var normal = fighter.lightCombatMoves.Single(m => m.moveName == "KickGroin_Sequence1");
                        PositionPair(fighter, target, normal);
                        Require(fighter.ExecuteAttack(normal, target, false), "Ordinary attack starts after Ultimate", ref checks);
                        fighter.SourcePlayback.Cancel();
                    }
                    finally { fighter.SequenceEnded -= finished; }
                }
                var state = new BomBattleState();
                state.Snapshot(JObject.Parse("{'matchId':'test','rules':'RAGE','maxHp':1000000," +
                    "'sides':{'A':{'shownHp':900000,'ultimate':{'energy':12,'threshold':12}}}}"));
                var hudPrefab = game.hudPrefab ? game.hudPrefab : UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/UI/DuelHUD/Fighting Game HUD.prefab").GetComponent<DuelHud>();
                Require(hudPrefab, "Duel HUD asset exists (scene assignment is preserved)", ref checks);
                var hud = UnityEngine.Object.Instantiate(hudPrefab);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(hud.gameObject, game.gameObject.scene);
                hud.ServerState(state);
                Require(hud.fighters[0].hpValue.text.Contains("9,000") &&
                    hud.fighters[0].hpValue.text.Contains("10,000"), "HUD centi HP uses snapshot maximum", ref checks);
                Require(hud.fighters[0].energyValue.text.Contains("12 / 12") &&
                    !hud.fighters[0].guard.text.Contains("SHIELD"), "HUD tickets and hidden block", ref checks);
                var effects = game.gameObject.AddComponent<BomStatusVfx>();
                effects.Initialize(game);
                effects.SyncRage("A", state.A.UltimateReady, "");
                Require(effects.UltimateAuraActive("A") && effects.ActiveStatusCount("A") == 0,
                    "READY aura uses its own instance, no retired status slots", ref checks);
                state.ActionStarted(JObject.Parse("{'kind':'ULTIMATE','actor':'A'}"));
                effects.SyncRage("A", state.A.UltimateReady, "");
                Require(!effects.UltimateAuraActive("A"), "Consumed Ultimate stops aura", ref checks);
                effects.PlayHealing("A");
                var healing = effects.HealingInstance("A");
                Require(healing && healing.activeSelf, "Healing VFX remains active", ref checks);
                effects.Clear();
                Require(!healing.activeSelf, "Effect cleanup", ref checks);
            }
            report.AppendLine("PASS: " + checks + " native/HUD-effect assertions; no imported clip was rewritten.");
            report.AppendLine("PENDING: Play Mode and production Socket.IO/BE acceptance, timing and visual review.");
            File.WriteAllText("Temp/FrankRetarget/RageEditorChecks.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        static void Require(bool condition, string description, ref int checks)
        {
            if (!condition) throw new InvalidOperationException("RAGE check failed: " + description);
            checks++;
        }

        static void Invoke(FrankBattlePairPlayback pair, string method, params object[] arguments)
        {
            typeof(FrankBattlePairPlayback).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(pair, arguments);
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateRage() => BomRageSetup.Validate();
    }
}
