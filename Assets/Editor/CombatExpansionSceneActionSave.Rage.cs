using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionSceneActionSave
    {
        // Persist only the retired entries and GameManager RAGE fields. All other scene bytes survive.
        public static void ApplyRageConfiguration(Scene scene, CharacterCombat[] fighters, GameManager game,
            string[] retired)
        {
            if (scene.path != BattlePath || !scene.isLoaded)
                throw new InvalidOperationException("RAGE configuration requires BattleScene.");
            byte[] original = File.ReadAllBytes(BattlePath);
            bool bom;
            string saved = Decode(original, out bom);
            string updated = saved;
            var documents = Documents(saved);
            var removals = fighters.SelectMany(f =>
            {
                ulong id = GlobalObjectId.GetGlobalObjectIdSlow(f).targetObjectId;
                return ReadList(documents[id], "lightCombatMoves").Entries
                    .Where(p => retired.Contains(p.Key)).Select(p => p.Value);
            }).OrderByDescending(span => span.Start).ToArray();
            foreach (var span in removals) updated = updated.Remove(span.Start, span.End - span.Start);
            ulong gameId = GlobalObjectId.GetGlobalObjectIdSlow(game).targetObjectId;
            var manager = Documents(updated)[gameId];
            string body = Regex.Replace(manager.Text, @"(?m)^  bomUltimateAction: [^\r\n]*",
                "  bomUltimateAction: Rage_Ultimate");
            string newline = Newline(saved);
            foreach (string id in retired)
                body = body.Replace("    - " + id + newline, "");
            body = body.Replace("  - Vol10_CmnAtemi" + newline, "  - SlapFace_Sequence1" + newline);
            string rageList = "  bomRageAttackActions:" + newline +
                string.Join(newline, game.bomRageAttackActions.Select(id => "  - " + id)) + newline;
            if (!body.Contains("  bomRageAttackActions:")) body = body.Replace("  bomUltimateAction:",
                rageList + "  bomUltimateAction:");
            string[] kicks = { "KickGroin_Sequence1", "KickGroin_Sequence2" };
            foreach (string id in kicks)
                if (!body.Contains("    - " + id + newline))
                    body = body.Replace("    - SlapFace_Sequence2" + newline,
                        "    - SlapFace_Sequence2" + newline + "    - " + id + newline);
            updated = updated.Remove(manager.Start, manager.End - manager.Start).Insert(manager.Start, body);
            string backup = "Library/CombatExpansionTools/SceneSnapshots/Rage_" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(backup);
            ReplaceAtomically(Path.GetFullPath(BattlePath), original, Encode(updated, bom), backup);
            AssetDatabase.ImportAsset(BattlePath);
        }
    }
}
