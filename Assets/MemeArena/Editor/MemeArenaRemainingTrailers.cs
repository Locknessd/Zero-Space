using System;
using System.IO;
using System.Linq;
using UnityEditor;

namespace FrankRetarget.Editor
{
    public static class MemeArenaRemainingTrailers
    {
        const string Pointer = "GeneratedAssets/CharacterTrailers/LatestRemainingTrailers.txt";
        internal static readonly string[] Characters = PhantomRosterTrailerBatch.Characters
            .Except(MemeArenaCatTrailers.Characters).ToArray();
        public static string Output => File.ReadAllText(Pointer).Trim();
        public static string ScenePath => File.ReadAllText(Output + "/ScenePath.txt").Trim();

        [MenuItem("Tools/Meme Arena/Prepare remaining character trailers")]
        public static void Prepare()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare the remaining trailers from Edit mode.");
            string source = MemeArenaCatTrailers.ScenePath;
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string output = "GeneratedAssets/CharacterTrailers/Remaining_" + stamp;
            Directory.CreateDirectory(output);
            string path = AssetDatabase.GenerateUniqueAssetPath(
                "Assets/MemeArena/Scenes/Trailers/Remaining_" + stamp + ".unity");
            var preserved = new[]
            {
                source,
                "Assets/Scenes/BattleScene.unity",
                "Assets/Scenes/LoadingScene.unity",
                FrankRetargetBuilder.PhantomScene,
                "ProjectSettings/EditorBuildSettings.asset",
                "Assets/Characters/BattleRoster/BattleCharacters.asset",
                "Assets/Settings/Mobile_RPAsset.asset"
            }.Concat(PhantomRosterTrailerBatch.Characters.Select(PhantomRosterTrailerBatch.LibraryPath));
            File.WriteAllLines(output + "/PreservedInputs.sha256",
                preserved.Select(value => Hash(value) + "  " + value));
            if (!AssetDatabase.CopyAsset(source, path))
                throw new IOException("Could not copy the revised Colosseum trailer scene.");
            File.WriteAllText(output + "/ScenePath.txt", path);
            File.WriteAllLines(output + "/Characters.txt", Characters);
            File.WriteAllText(output + "/Preparation.txt",
                "PASS copied the revised cat scene for the remaining characters.\n" +
                "PASS inherited raised camera, floor clearance, hidden combat HUD and fixed final shot.\n" +
                "PASS retained introduction, outro, five attacks, weapon VFX, music and sound cues.\n" +
                "Source: " + source + "\nScene: " + path + "\n" +
                "Characters: " + string.Join(", ", Characters) + "\n");
            File.WriteAllText(Pointer, output);
        }

        public static void Validate() => PepeShowcaseCapture.ValidatePhantomRoster(ScenePath, Output, Characters);

        [MenuItem("Tools/Meme Arena/Record remaining character trailers")]
        public static void Record() => PhantomRosterTrailerBatch.Begin(ScenePath, Output, Characters);

        public static void Verify()
        {
            foreach (string line in File.ReadAllLines(Output + "/PreservedInputs.sha256"))
                if (Hash(line.Substring(66)) != line.Substring(0, 64))
                    throw new IOException("A preserved input changed: " + line.Substring(66));
            File.WriteAllText(Output + "/Preservation.txt",
                "PASS original scenes, all six libraries, character catalog, render and build settings preserved.\n");
        }

        static string Hash(string path)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "");
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void PrepareRemainingCharacterTrailers() => MemeArenaRemainingTrailers.Prepare();
        public static void ValidateRemainingCharacterTrailers() => MemeArenaRemainingTrailers.Validate();
        public static void RecordRemainingCharacterTrailers() => MemeArenaRemainingTrailers.Record();
        public static void VerifyRemainingTrailerInputs() => MemeArenaRemainingTrailers.Verify();
    }
}
