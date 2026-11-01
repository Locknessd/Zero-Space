using System;
using System.IO;
using System.Linq;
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
        [MenuItem("Tools/Battle/Stage/Use original street map")]
        public static void UseOriginalStreet()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Switch the street background in Edit Mode.");
            var scene = SceneManager.GetSceneByPath(BattlePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Open BattleScene first.");
            PrepareLegacyStreet();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(LegacyStreetPath);
            if (!prefab)
                throw new InvalidOperationException("The original street prefab could not be prepared.");
            var roots = scene.GetRootGameObjects();
            var instance = roots.SingleOrDefault(root =>
                PrefabUtility.GetCorrespondingObjectFromSource(root) == prefab);
            var disabled = roots.Where(root => root.name == "BOM Meme Plaza" ||
                root.GetComponent<MemeArenaStage>()).ToArray();
            var lights = StreetRoots.Where(name => name != "BOM Meme Plaza")
                .Select(name => roots.Single(root => root.name == name)).ToArray();
            byte[] originalBytes = File.ReadAllBytes(BattlePath);
            string original = File.ReadAllText(BattlePath);
            string output = original;
            foreach (var root in disabled)
                output = ActiveFlag(output, root, false);
            foreach (var root in lights)
                output = ActiveFlag(output, root, true);
            if (instance)
                output = ActiveFlag(output, instance, true);
            output = LegacyRenderFields(output);

            string folder = "Library/LegacyStreetRestore/" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(folder + "/BattleScene.saved-before.unity", originalBytes);
            if (!EditorSceneManager.SaveScene(scene, folder + "/BattleScene.live-before.unity", true))
                throw new IOException("Cannot preserve the current scene before restoring the old street.");
            foreach (var root in disabled.Concat(lights))
            {
                Undo.RecordObject(root, "Restore original street environment");
                root.SetActive(lights.Contains(root));
                if (PrefabUtility.IsPartOfPrefabInstance(root))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(root);
            }
            bool added = !instance;
            if (added)
            {
                instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                Undo.RegisterCreatedObjectUndo(instance, "Restore original street environment");
            }
            instance.name = LegacyStreetName;
            instance.SetActive(true);
            PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            var previous = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(scene);
            RenderSettings.fog = false;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = .01f;
            RenderSettings.fogColor = new Color(.5f, .5f, .5f);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.35f, .43f, .58f);
            RenderSettings.ambientEquatorColor = new Color(.24f, .29f, .38f);
            RenderSettings.ambientGroundColor = new Color(.14f, .12f, .16f);
            RenderSettings.ambientIntensity = 1;
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            if (!EditorSceneManager.SaveScene(scene, folder + "/BattleScene.live-after.unity", true))
                throw new IOException("Cannot snapshot the restored street.");
            if (added)
                output = AddLegacyInstance(output, File.ReadAllText(folder + "/BattleScene.live-after.unity"));
            CommitLegacyScene(originalBytes, output);
            EditorSceneManager.MarkSceneDirty(scene);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            File.WriteAllText(folder + "/Result.txt", "Restored original brick-wall, graffiti and neon street.\n" +
                "Source: " + LegacySource + "\n" +
                "Active map: " + instance.name + "\n" +
                string.Join("\n", disabled.Select(root => root.name + ": active=" + root.activeSelf)));
            Debug.Log("Original brick-wall street restored. Background-only backup: " + folder);
        }
    }
}
