using System;
using System.IO;
using UnityEditor;

namespace FrankRetarget.Editor
{
    [InitializeOnLoad]
    internal static class PhantomRosterTrailerBatch
    {
        internal const string DefaultOutput = "GeneratedAssets/CharacterTrailers/PhantomCamera_CloseFinal";
        const string Key = "PhantomRosterTrailers.Batch";
        internal static string Output => SessionState.GetString(Key + ".output", DefaultOutput);
        internal static readonly string[] Characters =
            { "pepe", "mankey", "cash_monkey", "neon_nutcase", "neon_streetcat", "ninja_neko" };
        internal static string CurrentId => SessionState.GetBool(Key, false)
            ? SessionState.GetString(Key + ".current", "") : "";
        internal static string LibraryPath(string id) => id == "pepe"
            ? "Assets/PepeShowcase/BomPepeTrailerLibrary.asset" : RosterTrailerBatch.LibraryPath(id);
        internal static string VideoPath(string id) => Output + "/" + id + "/BOM_" + id + "_PhantomCamera.mp4";

        static PhantomRosterTrailerBatch() => EditorApplication.update += Tick;

        internal static void Begin(string scenePath = null, string outputPath = null, string[] characterIds = null)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Key, false) ||
                RosterTrailerBatch.CurrentId != "")
                throw new InvalidOperationException("Start one character trailer batch from Edit mode.");
            var selected = characterIds ?? Characters;
            if (selected.Length == 0 || new System.Collections.Generic.HashSet<string>(selected).Count != selected.Length)
                throw new ArgumentException("Choose at least one character without duplicate IDs.");
            foreach (string id in selected)
                if (!File.Exists(LibraryPath(id)))
                    throw new FileNotFoundException("Prepare the character trailer library first.", LibraryPath(id));
            SessionState.SetString(Key + ".scene", scenePath ?? FrankRetargetBuilder.PhantomScene);
            SessionState.SetString(Key + ".output", outputPath ?? DefaultOutput);
            SessionState.SetString(Key + ".characters", string.Join("\n", selected));
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/Status.txt", "STARTING " + selected.Length + " character trailers.\n");
            SessionState.SetInt(Key + ".index", -1);
            SessionState.SetString(Key + ".current", "");
            SessionState.SetString(Key + ".completed", "");
            SessionState.SetBool(Key, true);
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;
            try
            {
                var characters = SessionState.GetString(Key + ".characters", string.Join("\n", Characters)).Split('\n');
                int index = SessionState.GetInt(Key + ".index", -1);
                if (index >= 0)
                {
                    if (SessionState.GetInt("PepeShowcase.PlayCheck", 0) != 0) return;
                    string completed = SessionState.GetString(Key + ".completed", "");
                    if (completed != characters[index] || !File.Exists(VideoPath(completed)))
                        throw new IOException("Character capture did not finish: " + characters[index]);
                    File.AppendAllText(Output + "/Status.txt", "COMPLETE " + completed + "\n");
                }
                index++;
                if (index == characters.Length)
                {
                    SessionState.SetBool(Key, false);
                    SessionState.SetString(Key + ".current", "");
                    File.AppendAllText(Output + "/Status.txt", characters.Length == 6 ?
                        "COMPLETE ALL SIX\n" : "COMPLETE ALL " + characters.Length + "\n");
                    return;
                }
                string id = characters[index];
                Directory.CreateDirectory(Path.GetDirectoryName(VideoPath(id)));
                SessionState.SetInt(Key + ".index", index);
                SessionState.SetString(Key + ".current", id);
                SessionState.SetString(Key + ".completed", "");
                File.AppendAllText(Output + "/Status.txt", "RECORDING " + id + "\n");
                PepeShowcasePlayCheck.BeginRecording(SessionState.GetString(Key + ".scene",
                    FrankRetargetBuilder.PhantomScene));
            }
            catch (Exception error)
            {
                SessionState.SetBool(Key, false);
                SessionState.SetString(Key + ".current", "");
                File.AppendAllText(Output + "/Status.txt", "FAIL " + error + "\n");
                UnityEngine.Debug.LogException(error);
            }
        }

        internal static void CompleteRecording(string video)
        {
            string folder = Path.GetDirectoryName(video);
            foreach (string file in new[] { "BomRecording.txt", "BomRecordedCamera.txt", "ShowcaseAudio.wav" })
                File.Copy(PepeShowcaseSetup.Output + "/" + file, folder + "/" + file, true);
            SessionState.SetString(Key + ".completed", CurrentId);
        }
    }

    public static partial class FrankRetargetBuilder
    {
        [MenuItem("Tools/Pepe Showcase/Record all six Phantom camera trailers")]
        public static void RecordSixPhantomCharacterTrailers() => PhantomRosterTrailerBatch.Begin();

        public static void ValidateSixPhantomCharacterTrailers() => PepeShowcaseCapture.ValidatePhantomRoster();
    }
}
