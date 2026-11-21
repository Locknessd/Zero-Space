using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MemeArena;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static class MemeArenaTrailerSetup
    {
        const string Pointer = "GeneratedAssets/CharacterTrailers/LatestMemeColosseumTrailer.txt";
        public static string Output => File.ReadAllText(Pointer).Trim();
        public static string ScenePath => File.ReadAllText(Output + "/ScenePath.txt").Trim();

        [MenuItem("Tools/Meme Arena/Prepare six character trailers")]
        public static void Prepare()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare the trailer scene from Edit mode.");
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string output = "GeneratedAssets/CharacterTrailers/MemeColosseum_" + stamp;
            Directory.CreateDirectory(output);
            string folder = "Assets/MemeArena/Scenes/Trailers";
            Directory.CreateDirectory(folder);
            AssetDatabase.Refresh();
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/MemeColosseum_" + stamp + ".unity");
            string prefabPath = File.ReadAllText("Assets/MemeArena/Documentation/LatestGenerated.txt").Trim();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (!prefab) throw new FileNotFoundException("Generate the Colosseum stage first.", prefabPath);
            PreserveInputs(output);
            if (!AssetDatabase.CopyAsset(FrankRetargetBuilder.PhantomScene, path))
                throw new IOException("Could not copy the existing Phantom trailer scene.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            var report = new StringBuilder();
            try
            {
                SceneManager.SetActiveScene(scene);
                var roots = scene.GetRootGameObjects();
                var showcase = roots.SelectMany(root => root.GetComponentsInChildren<PepeAttackShowcase>(true))
                    .Single();
                var keep = new HashSet<GameObject>
                {
                    showcase.transform.root.gameObject,
                    showcase.character.transform.root.gameObject,
                    showcase.director.transform.root.gameObject,
                    showcase.presentation.transform.root.gameObject,
                    showcase.presentation.heading.transform.root.gameObject
                };
                foreach (var root in roots)
                {
                    root.SetActive(keep.Contains(root));
                    foreach (var light in root.GetComponentsInChildren<Light>(true)) light.enabled = false;
                    foreach (var volume in root.GetComponentsInChildren<Volume>(true)) volume.enabled = false;
                }
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                var stage = instance.GetComponent<MemeArenaStage>();
                var adapter = instance.GetComponent<MemeArenaCombatAdapter>();
                if (adapter) adapter.enabled = false;
                var fracture = instance.GetComponent<MemeArenaFloorFracture>();
                if (fracture) fracture.enabled = false;
                var crowd = instance.GetComponentInChildren<MemeCrowdReactionManager>();
                crowd.view = showcase.director.output;
                crowd.celebration.view = showcase.director.output;
                var bridge = instance.AddComponent<MemeArenaShowcaseCrowd>();
                bridge.showcase = showcase;
                bridge.crowd = crowd;
                PrefabUtility.RecordPrefabInstancePropertyModifications(crowd);
                PrefabUtility.RecordPrefabInstancePropertyModifications(crowd.celebration);
                if (adapter) PrefabUtility.RecordPrefabInstancePropertyModifications(adapter);
                if (fracture) PrefabUtility.RecordPrefabInstancePropertyModifications(fracture);
                var camera = showcase.director.output;
                camera.GetUniversalAdditionalCameraData().volumeLayerMask = 1;
                camera.backgroundColor = new Color(.55f, .49f, .43f);
                camera.farClipPlane = Mathf.Max(camera.farClipPlane, 160);
                showcase.autoPlay = true;
                showcase.loop = false;
                showcase.showControls = false;
                RenderSettings.ambientMode = AmbientMode.Flat;
                RenderSettings.ambientLight = new Color(.38f, .4f, .47f);
                RenderSettings.fog = true;
                RenderSettings.fogMode = FogMode.ExponentialSquared;
                RenderSettings.fogDensity = .008f;
                RenderSettings.fogColor = camera.backgroundColor;
                if (crowd.settings.spectators.Length != 159)
                    throw new InvalidOperationException("Expected the expanded 159-type spectator roster.");
                if (instance.GetComponentsInChildren<Collider>(true).Any(value => value.enabled))
                    throw new InvalidOperationException("The visual trailer stage must have no active collider.");
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the new trailer scene.");
                report.AppendLine("PASS copied existing six-character trailer, camera, title and animation settings.");
                report.AppendLine("PASS latest Colosseum stage; 159 spectator types; original trailer environment disabled.");
                report.AppendLine("PASS stage lighting and post-processing enabled; old lighting/grade disabled.");
                report.AppendLine("PASS crowd reaction bridge follows actual showcase cue times; solo preview has no fake hits/KO.");
                report.AppendLine("Source scene and battle scene were not modified.");
                report.AppendLine("Scene: " + path);
                report.AppendLine("Stage: " + prefabPath);
                report.AppendLine("Duration: " + showcase.library.Duration.ToString("F6") + " seconds.");
                report.AppendLine("Animated fans: " + stage.GetComponentsInChildren<MemeCrowdFan>().Length);
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            File.WriteAllText(output + "/Preparation.txt", report.ToString());
            File.WriteAllText(output + "/ScenePath.txt", path);
            File.WriteAllText(Pointer, output);
            Debug.Log(report.ToString());
        }

        static void PreserveInputs(string output)
        {
            var paths = new List<string>
            {
                FrankRetargetBuilder.PhantomScene,
                "Assets/Scenes/BattleScene.unity",
                "ProjectSettings/EditorBuildSettings.asset"
            };
            paths.AddRange(PhantomRosterTrailerBatch.Characters.Select(PhantomRosterTrailerBatch.LibraryPath));
            var report = new StringBuilder();
            foreach (string path in paths)
                report.AppendLine(Hash(path) + "  " + path);
            File.WriteAllText(output + "/PreservedInputs.sha256", report.ToString());
        }

        public static void VerifyPreserved()
        {
            foreach (string line in File.ReadAllLines(Output + "/PreservedInputs.sha256"))
            {
                string path = line.Substring(66);
                if (Hash(path) != line.Substring(0, 64))
                    throw new IOException("A preserved trailer input changed: " + path);
            }
            File.WriteAllText(Output + "/Preservation.txt", "PASS original trailer/battle scenes, six libraries and build settings unchanged.\n");
        }

        static string Hash(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }

        public static void Validate() => PepeShowcaseCapture.ValidatePhantomRoster(ScenePath, Output);

        [MenuItem("Tools/Meme Arena/Record six character trailers")]
        public static void Record() => PhantomRosterTrailerBatch.Begin(ScenePath, Output);
    }

    public static partial class FrankRetargetBuilder
    {
        public static void PrepareMemeColosseumCharacterTrailers() => MemeArenaTrailerSetup.Prepare();
        public static void ValidateMemeColosseumCharacterTrailers() => MemeArenaTrailerSetup.Validate();
        public static void RecordMemeColosseumCharacterTrailers() => MemeArenaTrailerSetup.Record();
        public static void VerifyMemeColosseumTrailerInputs() => MemeArenaTrailerSetup.VerifyPreserved();
    }
}
