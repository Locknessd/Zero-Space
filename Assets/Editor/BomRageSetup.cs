using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    // Reuses the existing calibrated Humanoid drivers; never rewrites the imported FBX sources.
    public static partial class BomRageSetup
    {
        const string ScenePath = "Assets/Scenes/BattleScene.unity";
        const string Folder = "Assets/CombatExpansion/Actions/";
        const string ReportPath = "Temp/FrankRetarget/RageValidation.txt";
        internal static readonly string[] Retired = { "Vol10_CmnAtemi", "Vol10_CmnAtemi2", "Vol10_CmnAtemi3" };

        public static void Probe()
        {
            var report = new StringBuilder("KickGroin source/retarget probe (joint distances, not skin contact)\n");
            using (var preview = new Preview())
                foreach (var attacker in preview.Fighters)
                    for (int sequence = 1; sequence <= 2; sequence++)
                    {
                        var target = preview.Fighters.Single(f => f != attacker);
                        var move = KickMove(attacker, sequence);
                        var measurement = Measure(preview, attacker, target, move);
                        report.Append(FormattableString.Invariant(
                            $"{move.moveName}/{attacker.name} attack={move.attackAnim.length:F3} "));
                        report.Append(FormattableString.Invariant(
                            $"reaction={move.hitAnim.length:F3} contact={measurement.Seconds:F4} "));
                        report.AppendLine(FormattableString.Invariant(
                            $"limb={measurement.Limb} jointGap={measurement.Gap:F4}"));
                    }
            Directory.CreateDirectory(Path.GetDirectoryName(ReportPath));
            File.WriteAllText(ReportPath, report.ToString());
        }

        [MenuItem("Tools/Battle/RAGE/Install RAGE actions")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("RAGE setup requires Edit Mode.");
            var scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open BattleScene first.");
            var game = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<GameManager>(true)).Single();
            var fighters = new[] { game.leftCombat, game.rightCombat };
            var report = new StringBuilder("RAGE installation: isolated Humanoid sampling; live BE validation pending.\n");
            using (var preview = new Preview())
                foreach (var fighter in fighters)
                {
                    var light = fighter.lightCombatMoves.Where(m => m != null && !Retired.Contains(m.moveName) &&
                        !m.moveName.StartsWith("KickGroin_Sequence", StringComparison.Ordinal)).ToList();
                    var source = preview.Fighters.Single(f => f.name == fighter.name);
                    var target = preview.Fighters.Single(f => f != source);
                    for (int sequence = 1; sequence <= 2; sequence++)
                    {
                        var move = KickMove(fighter, sequence);
                        var measured = Measure(preview, source, target, move);
                        move.actionDefinition = SaveDefinition(move.moveName + "_" + fighter.name,
                            KickDefinition(move, measured, target.Animator.avatar));
                        RequireValid(move, game.battleSfx.bank);
                        light.Add(move);
                        report.Append(FormattableString.Invariant(
                            $"{move.moveName}/{fighter.name} contact={measured.Seconds:F4}s "));
                        report.AppendLine(FormattableString.Invariant(
                            $"limb={measured.Limb} hip/foot proxy gap={measured.Gap:F4}m"));
                    }
                    Undo.RecordObject(fighter, "Install RAGE actions");
                    fighter.lightCombatMoves = light.ToArray();
                    var heavy = fighter.heavyCombatMoves.Where(m => m != null && m.moveName != "Rage_Ultimate").ToList();
                    var ultimate = UltimateMove(fighter);
                    RequireValid(ultimate, game.battleSfx.bank);
                    heavy.Add(ultimate);
                    fighter.heavyCombatMoves = heavy.ToArray();
                    EditorUtility.SetDirty(fighter);
                }
            CombatExpansionSceneActionSave.SaveLight(scene, fighters,
                new[] { "KickGroin_Sequence1", "KickGroin_Sequence2" });
            CombatExpansionSceneActionSave.Save(scene, fighters, new[] { "Rage_Ultimate" });
            CombatExpansionSceneActionSave.ApplyRageConfiguration(scene, fighters, game, Retired);
            game.bomUltimateAction = "Rage_Ultimate";
            for (int i = 0; i < game.bomSlotActions.Length; i++)
                if (Retired.Contains(game.bomSlotActions[i])) game.bomSlotActions[i] = "SlapFace_Sequence1";
            foreach (var pool in game.bomWeaponPools.Where(p => p != null && p.weaponId == BomWeaponId.None))
                pool.animations = pool.animations.Where(id => !Retired.Contains(id))
                    .Concat(new[] { "KickGroin_Sequence1", "KickGroin_Sequence2" }).Distinct().ToArray();
            EditorUtility.SetDirty(game);
            report.AppendLine("Four KickGroin source clips = two paired actions, available for both avatars.");
            report.AppendLine("Three retired actions removed from scene registries; original assets retained.");
            report.AppendLine("Ultimate uses exactly three existing authored cycles; original five-cycle move retained.");
            report.AppendLine("PENDING: live server sequence/late join, visual contact polish and lethal outcomes.");
            File.WriteAllText(ReportPath, report.ToString());
        }

        static CombatTripletData KickMove(CharacterCombat fighter, int sequence)
        {
            var template = fighter.lightCombatMoves.Single(m => m.moveName == "SlapFace_Sequence" + sequence);
            var move = JsonUtility.FromJson<CombatTripletData>(JsonUtility.ToJson(template));
            move.moveName = "KickGroin_Sequence" + sequence;
            move.actionDefinition = null;
            move.grounding = null;
            move.sourcePair.attacks = null;
            move.sourcePair.reactions = null;
            move.sourcePair.receiverFloorLift = null;
            move.sourcePair.attack = move.attackAnim = Clip(sequence, true);
            move.sourcePair.reaction = move.hitAnim = Clip(sequence, false);
            move.sourcePair.transferReceiverFingers = true;
            move.sourcePair.showWeapon = false;
            move.requiresExplicitSelection = true;
            return move;
        }

        static AnimationClip Clip(int sequence, bool attack)
        {
            string marker = sequence == 1 ? "01_AReceive_BGive_" : "02_AGive_BReceive_";
            string role = attack == (sequence == 1) ? "PairB" : "PairA";
            var paths = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Selected/KickGroin" })
                .Select(AssetDatabase.GUIDToAssetPath);
            string path = paths.Single(p => p.Contains(marker) && p.Contains(role));
            var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
                .Single(c => !c.name.StartsWith("__preview__", StringComparison.Ordinal));
            if (!clip.isHumanMotion || clip.legacy || clip.length <= 0)
                throw new InvalidOperationException("KickGroin needs an imported Humanoid clip: " + path);
            return clip;
        }

        static T SaveAsset<T>(string name, T prepared) where T : ScriptableObject
        {
            string path = Folder + name + ".asset";
            prepared.name = name;
            var saved = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!saved)
            {
                AssetDatabase.CreateAsset(prepared, path);
                saved = prepared;
            }
            else
            {
                EditorUtility.CopySerialized(prepared, saved);
                EditorUtility.SetDirty(saved);
                UnityEngine.Object.DestroyImmediate(prepared);
            }
            AssetDatabase.SaveAssetIfDirty(saved);
            return saved;
        }

        static CombatActionDefinition SaveDefinition(string name, CombatActionDefinition value) => SaveAsset(name, value);

        static void RequireValid(CombatTripletData move, BattleSfxBank bank)
        {
            var errors = move.actionDefinition.Validate(move, bank).ToArray();
            if (!move.IsValid || !move.sourcePair.Valid || errors.Length > 0)
                throw new InvalidOperationException(move.moveName + ": " + string.Join("; ", errors));
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void ProbeRageSources() => BomRageSetup.Probe();
        public static void InstallRage() => BomRageSetup.Install();
    }
}
