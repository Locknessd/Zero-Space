using System;
using System.IO;
using UnityEditor;

namespace FrankRetarget.Editor
{
    [InitializeOnLoad]
    public static class RosterTrailerBatch
    {
        internal const string AssetsRoot = "Assets/PepeShowcase/Roster";
        internal const string Output = "GeneratedAssets/CharacterTrailers";
        const string Key = "RosterTrailers.Batch";
        internal static readonly string[] Characters =
            { "mankey", "cash_monkey", "neon_nutcase", "neon_streetcat", "ninja_neko" };
        public static string CurrentId => SessionState.GetString("RosterTrailers.Current", "");
        internal static string LibraryPath(string id) => AssetsRoot + "/" + id + "_Library.asset";
        internal static string VideoPath(string id) => Output + "/" + id + "/BOM_" + id + "_CharacterTrailer.mp4";

        static RosterTrailerBatch() => EditorApplication.update += Tick;

        [MenuItem("Tools/Pepe Showcase/Record five roster character trailers")]
        public static void Begin()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || SessionState.GetBool(Key, false))
                throw new InvalidOperationException("Start the character trailer batch in Edit mode.");
            foreach (string id in Characters)
                if (!File.Exists(LibraryPath(id)))
                    throw new InvalidOperationException("Prepare the character trailer assets first.");
            Directory.CreateDirectory(Output);
            File.WriteAllText(Output + "/Status.txt", "STARTING five character trailers.\n");
            SessionState.SetInt(Key + ".index", -1);
            SessionState.SetString("RosterTrailers.Current", "");
            SessionState.SetString("RosterTrailers.Completed", "");
            SessionState.SetBool(Key, true);
        }

        static void Tick()
        {
            if (!SessionState.GetBool(Key, false) || EditorApplication.isPlayingOrWillChangePlaymode ||
                EditorApplication.isCompiling || EditorApplication.isUpdating)
                return;
            try
            {
                int current = SessionState.GetInt(Key + ".index", -1);
                if (current >= 0)
                {
                    if (SessionState.GetInt("PepeShowcase.PlayCheck", 0) != 0)
                        return;
                    string completed = SessionState.GetString("RosterTrailers.Completed", "");
                    if (completed != Characters[current] || !File.Exists(VideoPath(completed)))
                        throw new IOException("Character recording failed: " + Characters[current]);
                    File.AppendAllText(Output + "/Status.txt", "COMPLETE " + completed + "\n");
                }
                current++;
                if (current >= Characters.Length)
                {
                    SessionState.SetBool(Key, false);
                    SessionState.SetString("RosterTrailers.Current", "");
                    File.AppendAllText(Output + "/Status.txt", "COMPLETE ALL FIVE\n");
                    return;
                }
                string id = Characters[current];
                Directory.CreateDirectory(Path.GetDirectoryName(VideoPath(id)));
                SessionState.SetInt(Key + ".index", current);
                SessionState.SetString("RosterTrailers.Current", id);
                File.AppendAllText(Output + "/Status.txt", "RECORDING " + id + "\n");
                PepeShowcaseCapture.BeginBomTrailer();
            }
            catch (Exception error)
            {
                SessionState.SetBool(Key, false);
                SessionState.SetString("RosterTrailers.Current", "");
                File.AppendAllText(Output + "/Status.txt", "ERROR " + error + "\n");
                UnityEngine.Debug.LogException(error);
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void RecordRosterCharacterTrailers() => RosterTrailerBatch.Begin();
    }
}
