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
        static readonly string[] OpeningPool = { "Light_1", "Light_3", "Light_JPBOM", "Light_SIHO",
            "SlapFace_Sequence1", "SlapFace_Sequence2", "KickGroin_Sequence1", "KickGroin_Sequence2" };

        public static void ConfigureOpening()
        {
            // Keep any other unsaved scene work. The serialized scene patch only changes this same field.
            var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ScenePath);
            if (scene.IsValid() && scene.isLoaded)
                foreach (var game in scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)))
                {
                    var existing = game.bomRageAttackActions ?? Array.Empty<string>();
                    var updated = OpeningPool.Concat(existing).Distinct().ToArray();
                    if (existing.SequenceEqual(updated)) continue;
                    UnityEditor.Undo.RecordObject(game, "Restore ordinary light attack pool");
                    game.bomRageAttackActions = updated;
                    UnityEditor.EditorUtility.SetDirty(game);
                }
            ValidateOpening();
        }

        public static void ValidateOpening()
        {
            int checks = 0;
            var report = new StringBuilder("Offline opening/ordinary-pool checks; no BE or LiveKit connection.\n");
            using (var preview = new Preview())
            {
                var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
                Require(game.bomRageAttackActions.SequenceEqual(OpeningPool), "Saved eight-move RAGE pool", ref checks);
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var state = (BomBattleState)typeof(GameManager).GetField("_bom", flags).GetValue(game);
                state.Reset("offline-opening", 1000000, "RAGE");
                var select = typeof(GameManager).GetMethod("TrySelectBomMove", flags);
                var bank = game.battleSfx.bank;
                foreach (var source in preview.Fighters)
                {
                    var target = preview.Fighters.Single(f => f != source);
                    var side = source.name == "Mankey" ? PlayerUI.Side.Left : PlayerUI.Side.Right;
                    foreach (string id in OpeningPool)
                    {
                        var action = ChargeAction(side, null, 1);
                        action["animationId"] = id;
                        var args = new object[] { action, side, null, BomWeaponId.None, "" };
                        Require((bool)select.Invoke(game, args), "Ordinary selection: " + id + "/" + source.name,
                            ref checks);
                        var move = (CombatTripletData)args[2];
                        Require(move.moveName == id && GameManager.BomMoveMatchesWeapon(move, BomWeaponId.None),
                            "Correct unarmed action", ref checks);
                        var times = BattleHitDamageSequence.ContactTimes(bank.FindMove(move),
                            BomAnimationTimeline.Duration(move));
                        Require(times.Length == 1 && times[0] < BomAnimationTimeline.Duration(move),
                            "Original one-contact timing", ref checks);
                        PositionPair(source, target, move);
                        Require(source.ExecuteAttack(move, target, false), "Native pair starts", ref checks);
                        try
                        {
                            source.SourcePlayback.EvaluateAt(times[0]);
                            foreach (var fighter in new[] { source, target })
                            {
                                Vector3 point = fighter.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
                                Require(float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z),
                                    "Finite contact pose", ref checks);
                            }
                            report.Append(FormattableString.Invariant($"{source.name}/{id}: contact={times[0]:F3}s "));
                            report.AppendLine(FormattableString.Invariant(
                                $"total={BomAnimationTimeline.EstimatedTotal(move):F3}s"));
                        }
                        finally
                        {
                            source.SourcePlayback?.Cancel();
                            source.ResetCombat();
                            target.ResetCombat();
                        }
                    }
                }
                CheckStartBanner(preview, ref checks);
            }
            report.AppendLine("PASS: " + checks + " pool, native-pose and READY/FIGHT lifecycle assertions.");
            report.AppendLine("PENDING: production match/late-join and frontend video acceptance.");
            File.WriteAllText("Temp/FrankRetarget/OpeningValidation.txt", report.ToString());
            Debug.Log(report.ToString());
        }

        static void CheckStartBanner(Preview preview, ref int checks)
        {
            var root = new GameObject("Offline opening canvas", typeof(RectTransform), typeof(Canvas));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview.Fighters[0].gameObject.scene);
            var owner = preview.Fighters[0].gameObject.AddComponent<BomArenaHud>();
            var skin = Resources.Load<BomApprovedHudSkin>("Bom/ApprovedHudSkin");
            var font = skin && skin.font ? skin.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var design = BomApprovedHudView.Rect(root.transform, "Opening review design", new Vector2(.5f, .5f),
                Vector2.zero, new Vector2(1920, 1080), new Vector2(.5f, .5f));
            var banner = BomMatchStartBanner.Create(owner, design, font);
            typeof(BomArenaHud).GetField("startBanner", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(owner, banner);
            var render = typeof(BomMatchStartBanner).GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic);
            float scale = Time.timeScale;
            try
            {
                Require(!banner.IsVisible && banner.ObserveMatch("new-match", true), "Fresh match starts READY", ref checks);
                render.Invoke(banner, new object[] { .2f });
                Require(banner.IsVisible && banner.Caption == "READY", "READY stage", ref checks);
                CaptureOpening(root.GetComponent<Canvas>(), banner, "READY");
                render.Invoke(banner, new object[] { .85f });
                Require(banner.IsVisible && banner.Caption == "FIGHT!", "FIGHT stage", ref checks);
                CaptureOpening(root.GetComponent<Canvas>(), banner, "FIGHT");
                Require(!banner.ObserveMatch("new-match", true) && banner.Caption == "FIGHT!",
                    "Duplicate snapshot/promotion does not restart READY", ref checks);
                render.Invoke(banner, new object[] { 1.5f });
                Require(!banner.IsVisible && !banner.ObserveMatch("new-match", true), "Ends once per match", ref checks);
                Require(!banner.ObserveMatch("joined-mid-match", false) && !banner.IsVisible &&
                    !banner.ObserveMatch("joined-mid-match", true), "Late join never replays start", ref checks);
                Require(banner.ObserveMatch("next-match", true), "Sequential next match starts", ref checks);
                owner.SetNotice("FIGHTER A WINS");
                Require(!banner.IsVisible, "Match result supersedes intro", ref checks);
                Require(Time.timeScale == scale && !banner.GetComponent<CanvasGroup>().blocksRaycasts,
                    "No time-scale change or input blocking", ref checks);
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateRageOpening() => BomRageSetup.ValidateOpening();
        public static void ConfigureRageOpening() => BomRageSetup.ConfigureOpening();
    }
}
