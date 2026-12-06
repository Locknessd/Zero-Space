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
        [UnityEditor.MenuItem("Tools/Battle/RAGE/Validate charge release routing")]
        public static void ValidateCharges()
        {
            int checks = 0;
            var report = new StringBuilder("Offline RAGE charge validation; no Socket.IO or LiveKit connection.\n");
            try
            {
                using var preview = new Preview();
                var game = preview.Fighters[0].gameObject.scene.GetRootGameObjects()
                    .SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
                const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var state = (BomBattleState)typeof(GameManager).GetField("_bom", flags).GetValue(game);
                var select = typeof(GameManager).GetMethod("TrySelectBomMove", flags);
                state.Reset("offline-charge-validation", 1000000, "RAGE");
                game.bomAllowLegacySlotFallback = false;
                foreach (PlayerUI.Side side in new[] { PlayerUI.Side.Left, PlayerUI.Side.Right })
                {
                    var ordinary = ChargeAction(side, null, 1);
                    var move = Select(ordinary, side);
                    Require(game.bomRageAttackActions.Contains(move.moveName), "ordinary uses RAGE pool", ref checks);
                    for (int slot = 0; slot < 10; slot++)
                    {
                        Require(BomWeaponProtocol.TryRead(new JObject { ["slot"] = slot }, true,
                            out var weapon, out _), "slot maps to a weapon", ref checks);
                        var counts = game.BomMoves(side, weapon).Select(m => Contacts(m)).Where(n => n > 0)
                            .Distinct().OrderBy(n => n).ToArray();
                        Require(counts.Length > 0, "slot has authored contacts: " + slot, ref checks);
                        foreach (int count in counts)
                        {
                            var action = ChargeAction(side, slot, count);
                            var selected = Select(action, side);
                            Require(GameManager.BomMoveMatchesWeapon(selected, weapon) && Contacts(selected) == count,
                                "RAGE skill matches weapon and server hit count", ref checks);
                            Require(BomDamagePlan.TryCreate(action, count, out var plan, out _) &&
                                plan.TotalHpLoss == 4294967311L && plan.ServerHitCount == plan.VisualHitCount,
                                "64-bit charge plan matches actual clip", ref checks);
                            report.AppendLine(side + " slot=" + slot + " hits=" + count + " animation=" + selected.moveName);
                        }
                        var unavailable = ChargeAction(side, slot, counts.Max() + 1);
                        object[] rejected = { unavailable, side, null, BomWeaponId.None, "" };
                        Require(!(bool)select.Invoke(game, rejected) &&
                            ((string)rejected[4]).Contains("requiredContacts="),
                            "unknown hit count reports a clear contract mismatch", ref checks);
                    }
                }
                report.AppendLine("PASS: " + checks + " checks on real BattleScene registries for both avatars.");
                report.AppendLine("PENDING: live BE action, actual VFX, emitted signals and target GPU deployment.");

                int Contacts(CombatTripletData data) => BattleHitDamageSequence.ContactTimes(
                    game.battleSfx.bank.FindMove(data), BomAnimationTimeline.Duration(data)).Length;

                CombatTripletData Select(JObject action, PlayerUI.Side side)
                {
                    object[] args = { action, side, null, BomWeaponId.None, "" };
                    Require((bool)select.Invoke(game, args), "action selects successfully: " + args[4], ref checks);
                    return (CombatTripletData)args[2];
                }
            }
            catch (Exception error)
            {
                report.AppendLine("FAIL: " + error);
                throw;
            }
            finally
            {
                Directory.CreateDirectory("Temp/FrankRetarget");
                File.WriteAllText("Temp/FrankRetarget/RageChargeValidation.txt", report.ToString());
                Debug.Log("[BOM RAGE charge validation] " + report);
            }
        }

        static JObject ChargeAction(PlayerUI.Side side, int? slot, int contacts)
        {
            const long total = 4294967311L;
            return new JObject {
                ["actionId"] = "offline-" + side + "-" + slot,
                ["kind"] = "ATTACK", ["actor"] = side == PlayerUI.Side.Left ? "A" : "B",
                ["target"] = side == PlayerUI.Side.Left ? "B" : "A", ["slot"] = slot,
                ["damage"] = total, ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 120000,
                ["finalOfTurn"] = true,
                ["hitTimeline"] = new JArray(Enumerable.Range(1, contacts).Select(i => new JObject {
                    ["hitIndex"] = i, ["hpLoss"] = total / contacts + (i <= total % contacts ? 1 : 0),
                    ["blockLoss"] = 0
                }))
            };
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateRageCharges() => BomRageSetup.ValidateCharges();
    }
}
