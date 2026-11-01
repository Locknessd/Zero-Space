using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

namespace FrankRetarget.Editor
{
    public static partial class BattleStageSetup
    {
        static string LegacyRenderFields(string saved)
        {
            string source = Documents(File.ReadAllText(LegacySource), 104).Single().Value;
            var target = Documents(saved, 104).Single();
            string changed = target.Value;
            foreach (string field in new[] { "m_Fog", "m_FogColor", "m_FogMode", "m_FogDensity",
                "m_AmbientSkyColor", "m_AmbientEquatorColor", "m_AmbientGroundColor", "m_AmbientIntensity",
                "m_AmbientMode", "m_SkyboxMaterial" })
            {
                var value = Regex.Match(source, @"(?m)^  " + field + @": ([^\r\n]*)");
                if (!value.Success)
                    throw new InvalidOperationException("Original environment field is missing: " + field);
                changed = Value(changed, field, value.Groups[1].Value);
            }
            return ReplaceDocument(saved, target, changed);
        }

        static string AddLegacyInstance(string saved, string live)
        {
            string guid = AssetDatabase.AssetPathToGUID(LegacyStreetPath);
            var instance = Documents(live, 1001).Single(doc =>
                Regex.IsMatch(doc.Value, @"m_SourcePrefab: \{fileID: \d+, guid: " + guid));
            string instanceId = Regex.Match(instance.Value, @"^--- !u!1001 &(\d+)").Groups[1].Value;
            var all = Regex.Matches(live, @"(?ms)^--- !u!\d+ &\d+[^\r\n]*\r?\n.*?(?=^--- !u!|\z)")
                .Cast<Match>().ToArray();
            var linked = all.Where(doc =>
                doc.Value.Contains("m_PrefabInstance: {fileID: " + instanceId + "}")).ToArray();
            var additions = new[] { instance }.Concat(linked).ToArray();
            foreach (var doc in additions)
            {
                string header = doc.Value.Substring(0, doc.Value.IndexOf('\n'));
                if (saved.Contains(header + "\n"))
                    throw new InvalidOperationException("A new street object conflicts with a saved scene ID.");
            }
            var liveRoots = Documents(live, 1660057539).Single();
            string rootId = new[] { instanceId }.Concat(linked.Select(doc =>
                Regex.Match(doc.Value, @"^--- !u!\d+ &(\d+)").Groups[1].Value))
                .Single(id => liveRoots.Value.Contains("  - {fileID: " + id + "}"));
            var savedRoots = Documents(saved, 1660057539).Single();
            string newline = saved.Contains("\r\n") ? "\r\n" : "\n";
            string output = ReplaceDocument(saved, savedRoots,
                savedRoots.Value + "  - {fileID: " + rootId + "}" + newline);
            return output.Insert(savedRoots.Index, string.Concat(additions.Select(doc => doc.Value)));
        }

        static void CommitLegacyScene(byte[] original, string output)
        {
            if (!File.ReadAllBytes(BattlePath).SequenceEqual(original))
                throw new IOException("BattleScene changed on disk while restoring its background.");
            string temporary = BattlePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                bool bom = original.Length >= 3 && original[0] == 239 && original[1] == 187 && original[2] == 191;
                File.WriteAllText(temporary, output, new UTF8Encoding(bom));
                File.Replace(temporary, BattlePath, null);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
        }
    }
}
