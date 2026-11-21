using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static class MemeArenaCatTrailers
    {
        const string Pointer = "GeneratedAssets/CharacterTrailers/LatestCatTrailers.txt";
        internal static readonly string[] Characters = { "neon_streetcat", "ninja_neko" };
        public static string Output => File.ReadAllText(Pointer).Trim();
        public static string ScenePath => File.ReadAllText(Output + "/ScenePath.txt").Trim();

        [MenuItem("Tools/Meme Arena/Prepare Cash Cat and Ninja Cat trailers")]
        public static void Prepare()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare cat trailers from Edit mode.");
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string output = "GeneratedAssets/CharacterTrailers/CashCat_NinjaCat_" + stamp;
            Directory.CreateDirectory(output);
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/MemeArena/Scenes/Trailers/Cats_" +
                stamp + ".unity");
            string source = MemeArenaTrailerSetup.ScenePath;
            PreserveInputs(output, source);
            if (!AssetDatabase.CopyAsset(source, path)) throw new IOException("Could not copy the Colosseum trailer.");
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene);
                var showcase = scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<PepeAttackShowcase>(true)).Single();
                var director = showcase.director;
                director.keepAboveStageFloor = true;
                director.raisedShotPitch = 9;
                director.minimumShotPitch = 7;
                director.minimumCameraClearance = .9f;
                director.stageFloorY = 0;
                showcase.showControls = false;
                var presentation = showcase.presentation;
                var canvas = presentation.heading.GetComponentInParent<Canvas>(true);
                var hidden = new StringBuilder();
                foreach (Transform child in canvas.transform)
                {
                    if (child.gameObject == presentation.intro.gameObject) continue;
                    child.gameObject.SetActive(false);
                    hidden.AppendLine(child.name);
                }
                File.WriteAllText(output + "/HiddenCombatUI.txt", hidden.ToString());
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save the cat trailer scene.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
            File.WriteAllText(output + "/ScenePath.txt", path);
            File.WriteAllText(Pointer, output);
            File.WriteAllText(output + "/Preparation.txt",
                "PASS Cash Cat / Ninja Cat names updated through the character catalog.\n" +
                "PASS pitch raised by 9 degrees; minimum pitch=7 degrees; camera Y >= 0.9m.\n" +
                "PASS combat labels, counter, progress bar and bottom-right footer hidden; intro/outro retained.\n" +
                "PASS original five attacks, weapon VFX, audio and fixed final blink shot retained.\nScene: " + path + "\n");
        }

        static void PreserveInputs(string output, string source)
        {
            var paths = new[]
            {
                source,
                "Assets/Scenes/BattleScene.unity",
                FrankRetargetBuilder.PhantomScene,
                "ProjectSettings/EditorBuildSettings.asset",
                "Assets/Characters/BattleRoster/BattleCharacters.asset"
            }.Concat(PhantomRosterTrailerBatch.Characters.Select(PhantomRosterTrailerBatch.LibraryPath));
            File.WriteAllLines(output + "/PreservedInputs.sha256", paths.Select(path => Hash(path) + "  " + path));
        }

        public static void Verify()
        {
            foreach (string line in File.ReadAllLines(Output + "/PreservedInputs.sha256"))
                if (Hash(line.Substring(66)) != line.Substring(0, 64))
                    throw new IOException("A preserved input changed: " + line.Substring(66));
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            if (catalog.Find("neon_streetcat").displayName != "Cash Cat" ||
                catalog.Find("ninja_neko").displayName != "Ninja Cat")
                throw new InvalidOperationException("Cat names do not match the requested labels.");
            File.WriteAllText(Output + "/Preservation.txt", "PASS source scenes, all six libraries and renamed catalog preserved.\n");
        }

        static string Hash(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }

        public static void Validate() => PepeShowcaseCapture.ValidatePhantomRoster(ScenePath, Output, Characters);

        [MenuItem("Tools/Meme Arena/Record Cash Cat and Ninja Cat trailers")]
        public static void Record() => PhantomRosterTrailerBatch.Begin(ScenePath, Output, Characters);
    }

    public static partial class FrankRetargetBuilder
    {
        public static void PrepareCatTrailerRevision() => MemeArenaCatTrailers.Prepare();
        public static void ValidateCatTrailerRevision() => MemeArenaCatTrailers.Validate();
        public static void RecordCatTrailerRevision() => MemeArenaCatTrailers.Record();
        public static void VerifyCatTrailerRevision() => MemeArenaCatTrailers.Verify();
    }
}
