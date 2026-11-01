using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace FrankRetarget.Editor
{
    public static partial class BattleStageSetup
    {
        const string LegacyStreetFolder = "Assets/Rendering/LegacyStreet";
        const string LegacyStreetPath = LegacyStreetFolder + "/OriginalStreet.prefab";
        const string LegacyStreetName = "Original Street - brick walls and neon";
        const string LegacySource = "GeneratedAssets/MemeArena/SceneBackup_20261013_215312/BattleScene.unity";

        public static void PrepareLegacyStreet()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Restore the old street in Edit Mode.");
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LegacyStreetPath))
                return;
            if (!AssetDatabase.IsValidFolder(LegacyStreetFolder))
                AssetDatabase.CreateFolder("Assets/Rendering", "LegacyStreet");
            string staging = "Assets/Editor/LegacyStreetSource_" + Guid.NewGuid().ToString("N") + ".unity";
            var source = default(Scene);
            GameObject container = null;
            try
            {
                File.Copy(LegacySource, staging);
                AssetDatabase.ImportAsset(staging, ImportAssetOptions.ForceSynchronousImport);
                source = EditorSceneManager.OpenPreviewScene(staging);
                var environments = source.GetRootGameObjects().Where(root => root.name == "Environment" ||
                    root.name == "Environment (1)" || root.name == "Environment (2)").ToArray();
                if (environments.Length != 3)
                    throw new InvalidOperationException("The original three street sections are missing.");
                container = new GameObject("OriginalStreet");
                SceneManager.MoveGameObjectToScene(container, source);
                foreach (var environment in environments)
                {
                    var copy = Object.Instantiate(environment);
                    copy.name = environment.name;
                    SceneManager.MoveGameObjectToScene(copy, source);
                    copy.transform.SetParent(container.transform, true);
                }
                if (container.GetComponentsInChildren<CharacterCombat>(true).Length != 0 ||
                    container.GetComponentsInChildren<GameManager>(true).Length != 0)
                    throw new InvalidOperationException("The street copy contains an unexpected fighter or manager.");
                var renderers = container.GetComponentsInChildren<Renderer>(true);
                var report = new StringBuilder("Original street environment restored from: " + LegacySource + "\n");
                report.AppendLine("Sections=" + environments.Length + "; renderers=" + renderers.Length);
                foreach (var material in renderers.SelectMany(renderer => renderer.sharedMaterials)
                    .Where(material => material).Distinct())
                    report.AppendLine(material.name + "; " + material.shader.name + "; " +
                        AssetDatabase.GetAssetPath(material));
                report.AppendLine("Scripts: " + string.Join(", ", container.GetComponentsInChildren<MonoBehaviour>(true)
                    .Where(component => component).Select(component => component.GetType().Name).Distinct()));
                Directory.CreateDirectory("Library/LegacyStreetRestore");
                File.WriteAllText("Library/LegacyStreetRestore/Assets.txt", report.ToString());
                PrefabUtility.SaveAsPrefabAsset(container, LegacyStreetPath);
            }
            finally
            {
                if (container)
                    Object.DestroyImmediate(container);
                if (source.IsValid())
                    EditorSceneManager.ClosePreviewScene(source);
                if (File.Exists(staging))
                    AssetDatabase.DeleteAsset(staging);
            }
        }
    }
}
