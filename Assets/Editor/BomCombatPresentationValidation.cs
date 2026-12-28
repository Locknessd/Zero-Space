using System;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        private const string CombatReview = "Temp/FrankRetarget/CombatPresentation/";
        private static int combatChecks;
        private static readonly StringBuilder combatReport = new StringBuilder();

        [MenuItem("Tools/Battle/Combat HUD/Validate and Capture HP + KO (Offline)")]
        public static void ValidateCombatPresentation()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Run offline presentation checks in Edit Mode.");
            Directory.CreateDirectory(CombatReview);
            combatChecks = 0;
            combatReport.Clear();
            combatReport.AppendLine("Offline source/Editor GPU checks. No BE/LiveKit or production changes.");
            var settings = InstallCombatSettings();
            CheckHealthMotion(settings);
            CheckCombatGate();
            CheckCombatHud(settings);
            combatReport.AppendLine("PASS: " + combatChecks + " assertions.");
            combatReport.AppendLine("PENDING: live combat, FE decode, A/V, CPU Linux and NVIDIA runtime/FPS comparison.");
            File.WriteAllText(CombatReview + "validation.txt", combatReport.ToString());
            Debug.Log(combatReport.ToString());
        }

        [MenuItem("Tools/Battle/Combat HUD/Select Presentation Settings")]
        public static void SelectCombatSettings() => Selection.activeObject = InstallCombatSettings();

        private static BomCombatPresentationSettings InstallCombatSettings()
        {
            const string path = "Assets/Resources/Bom/CombatPresentation.asset";
            var settings = AssetDatabase.LoadAssetAtPath<BomCombatPresentationSettings>(path);
            if (settings) return settings;
            settings = ScriptableObject.CreateInstance<BomCombatPresentationSettings>();
            AssetDatabase.CreateAsset(settings, path);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        private static void CheckCombat(bool condition, string message)
        {
            if (!condition) throw new InvalidOperationException("Combat presentation: " + message);
            combatChecks++;
        }

        private static void CheckHealthMotion(BomCombatPresentationSettings style)
        {
            var hp = new BomHealthMotion();
            hp.Set(1000000, 1000000, true);
            hp.Set(800000, 1000000, false);
            hp.Advance(.1f, style);
            CheckCombat(hp.Main < 1 && hp.Main > .8f && hp.Trail == 1, "main leads held damage trail");
            float before = hp.Main;
            hp.Set(650000, 1000000, false);
            CheckCombat(hp.Main == before, "rapid hit retargets from visible HP");
            for (int i = 0; i < 100; i++)
            {
                float previous = hp.Main;
                hp.Advance(.01f, style);
                CheckCombat(hp.Main <= previous && hp.Trail >= hp.Main && hp.Trail <= 1,
                    "monotonic damage, bounded trail");
            }
            CheckCombat(Mathf.Abs(hp.Main - .65f) < .0001f && Mathf.Abs(hp.Trail - .65f) < .0001f,
                "both layers settle on authoritative HP");
            hp.Set(900000, 1000000, false);
            CheckCombat(hp.Main == .9f && hp.Trail == .9f, "healing never exposes a fake damage section");
            hp.Advance(.3f, style);
            CheckCombat(hp.Main == .9f && hp.Trail == .9f, "healing has no stale damage chip");
            hp.Set(-100, 1000000, false);
            CheckCombat(hp.Main == 0 && hp.Health == 0, "exact zero and negative clamp");
            hp.Set(long.MaxValue, 1000000, true);
            CheckCombat(hp.Main == 1 && hp.Trail == 1, "over-max correction clamps");
            hp.Set(350000, 1000000, true);
            CheckCombat(hp.Main == .35f && hp.Trail == .35f, "snapshot synchronizes immediately");
            hp.Set(1, long.MaxValue, true);
            hp.Advance(.2f, style);
            CheckCombat(hp.Main > 0 && hp.Main <= 1, "large centi values do not overflow");
            hp.Set(0, 0, true);
            CheckCombat(hp.Main == 0 && hp.Trail == 0, "unknown maximum stays empty");
            CheckCombat(BomDamageNumbers.Format(1) == "-0.01" &&
                BomDamageNumbers.Format(123456) == "-1,234.56", "damage text preserves authoritative centi precision");
        }

        private static void CheckCombatGate()
        {
            var gate = new BomCombatPresentationGate();
            gate.Observe("one");
            CheckCombat(gate.Hit("a", 1) && !gate.Hit("a", 1), "duplicate impact suppressed");
            CheckCombat(!gate.Observe("one") && gate.Hit("a", 2) && !gate.Hit("a", 1),
                "promotion keeps consumed contact watermark and allows future contacts");
            foreach (string reason in new[] { "TIMEOUT", "DRAW", "CANCELLED", "DISCONNECTED", "" })
            {
                gate.Observe(reason);
                CheckCombat(!gate.Result(new JObject { ["winner"] = "A", ["reason"] = reason }, true),
                    "non-KO result cannot start cinematic");
            }
            gate.Observe("ko");
            var ko = new JObject { ["winner"] = "B", ["reason"] = "KO" };
            CheckCombat(gate.Result(ko, true) && !gate.Result(ko, true), "KO consumes one result");
            gate.Observe("snapshot");
            CheckCombat(!gate.Result(ko, false) && !gate.Result(ko, true), "ended snapshot cannot replay KO");
            gate.Observe("next");
            CheckCombat(gate.Hit("a", 1) && gate.Result(ko, true), "consecutive match clears presentation dedup");
            CheckCombat(!BomCombatPresentationGate.IsKnockout(new JObject { ["winner"] = "DRAW", ["reason"] = "KO" }),
                "invalid winner cannot be invented");
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ValidateCombatPresentation() => BomRageSetup.ValidateCombatPresentation();
    }
}
