using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using MemeArena;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class BattleStageSetup
    {
        const string BattlePath = "Assets/Scenes/BattleScene.unity";
        static readonly string[] StreetRoots =
        {
            "BOM Meme Plaza", "Directional Light", "Global Volume", "Battle Color Grade"
        };

        [MenuItem("Tools/Battle/Stage/Use meme plaza map")]
        public static void UseMemePlaza()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Switch the battle background in Edit Mode.");
            var scene = SceneManager.GetSceneByPath(BattlePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open BattleScene before switching its background.");
            var roots = scene.GetRootGameObjects();
            var street = StreetRoots.Select(name => roots.Single(root => root.name == name)).ToArray();
            var arenas = roots.Where(root => root.GetComponent<MemeArenaStage>() ||
                root.name == LegacyStreetName).ToArray();
            if (arenas.Length == 0)
                throw new InvalidOperationException("The existing arena stage could not be located.");

            byte[] originalBytes = File.ReadAllBytes(BattlePath);
            string original = File.ReadAllText(BattlePath);
            string output = original;
            foreach (var root in street)
                output = ActiveFlag(output, root, true);
            foreach (var root in arenas)
                output = ActiveFlag(output, root, false);
            var render = Documents(output, 104).Single();
            string environment = Value(render.Value, "m_AmbientMode", "3");
            environment = Value(environment, "m_AmbientSkyColor", "{r: 0.25, g: 0.27, b: 0.31, a: 1}");
            environment = Value(environment, "m_Fog", "1");
            environment = Value(environment, "m_FogMode", "3");
            environment = Value(environment, "m_FogDensity", "0.012");
            environment = Value(environment, "m_FogColor", "{r: 0.28, g: 0.28, b: 0.36, a: 1}");
            output = ReplaceDocument(output, render, environment);

            string backup = "Library/BattleStageSwitch/" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            Directory.CreateDirectory(backup);
            File.WriteAllBytes(backup + "/BattleScene.saved-before.unity", originalBytes);
            if (!EditorSceneManager.SaveScene(scene, backup + "/BattleScene.live-before.unity", true))
                throw new IOException("Could not preserve the live scene before switching the background.");
            foreach (var root in street.Concat(arenas))
            {
                Undo.RecordObject(root, "Use original street background");
                root.SetActive(street.Contains(root));
                if (PrefabUtility.IsPartOfPrefabInstance(root))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            }
            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.25f, .27f, .31f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .012f;
            RenderSettings.fogColor = new Color(.28f, .28f, .36f);
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            EditorSceneManager.MarkSceneDirty(scene);

            if (!File.ReadAllBytes(BattlePath).SequenceEqual(originalBytes))
                throw new IOException("BattleScene changed on disk while preparing the background switch.");
            string temporary = BattlePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                bool bom = originalBytes.Length >= 3 && originalBytes[0] == 239 &&
                    originalBytes[1] == 187 && originalBytes[2] == 191;
                File.WriteAllText(temporary, output, new UTF8Encoding(bom));
                File.Replace(temporary, BattlePath, null);
            }
            finally
            {
                if (File.Exists(temporary))
                    File.Delete(temporary);
            }
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            File.WriteAllText(backup + "/Result.txt", "Original street map and lighting enabled.\n" +
                "Arena instances retained and disabled: " + arenas.Length + "\n" +
                string.Join("\n", street.Concat(arenas).Select(root => root.name + ": active=" + root.activeSelf)));
            Debug.Log("Original street background restored; arena instances retained. Backup: " + backup);
        }

        static string ActiveFlag(string scene, GameObject root, bool enabled)
        {
            string value = enabled ? "1" : "0";
            var source = PrefabUtility.GetCorrespondingObjectFromSource(root);
            if (!source)
            {
                ulong id = GlobalObjectId.GetGlobalObjectIdSlow(root).targetObjectId;
                var doc = Documents(scene, 1).Single(item => item.Value.StartsWith("--- !u!1 &" + id + "\n") ||
                    item.Value.StartsWith("--- !u!1 &" + id + "\r\n"));
                return ReplaceDocument(scene, doc, Value(doc.Value, "m_IsActive", value));
            }
            if (!AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long fileId))
                throw new InvalidOperationException("Cannot identify arena prefab: " + root.name);
            var instance = Documents(scene, 1001).Single(item =>
                item.Value.Contains("m_TransformParent: {fileID: 0}") &&
                Regex.IsMatch(item.Value, @"m_SourcePrefab: \{fileID: \d+, guid: " + guid));
            string pattern = @"(?m)(^    - target: \{fileID: " + fileId + @", guid: " + guid +
                @",\s*type: 3\}\r?\n      propertyPath: m_IsActive\r?\n      value: )([01])";
            var active = new Regex(pattern);
            if (active.Matches(instance.Value).Count > 1)
                throw new InvalidOperationException("Repeated arena active-state overrides.");
            string changed;
            if (active.IsMatch(instance.Value))
                changed = active.Replace(instance.Value, match => match.Groups[1].Value + value);
            else
            {
                string newline = scene.Contains("\r\n") ? "\r\n" : "\n";
                string entry = "    - target: {fileID: " + fileId + ", guid: " + guid + "," + newline +
                    "        type: 3}" + newline + "      propertyPath: m_IsActive" + newline +
                    "      value: " + value + newline + "      objectReference: {fileID: 0}" + newline;
                string header = "    m_Modifications:" + newline;
                if (!instance.Value.Contains(header))
                    throw new InvalidOperationException("Arena prefab has no modification list.");
                changed = instance.Value.Replace(header, header + entry);
            }
            return ReplaceDocument(scene, instance, changed);
        }

        static Match[] Documents(string scene, int type) => Regex.Matches(scene,
            @"(?ms)^--- !u!" + type + @" &\d+[^\r\n]*\r?\n.*?(?=^--- !u!|\z)").Cast<Match>().ToArray();

        static string Value(string document, string field, string value)
        {
            var property = new Regex(@"(?m)^  " + Regex.Escape(field) + @": [^\r\n]*");
            if (property.Matches(document).Count != 1)
                throw new InvalidOperationException("Expected one scene field: " + field);
            return property.Replace(document, "  " + field + ": " + value);
        }

        static string ReplaceDocument(string scene, Match document, string replacement) =>
            scene.Remove(document.Index, document.Length).Insert(document.Index, replacement);
    }
}
