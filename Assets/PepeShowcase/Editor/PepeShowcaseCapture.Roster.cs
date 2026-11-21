using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseCapture
    {
        static void ConfigureRosterRecording(PepeAttackShowcase showcase)
        {
            string id = PhantomRosterTrailerBatch.CurrentId;
            if (id == "") id = RosterTrailerBatch.CurrentId;
            if (id == "")
                return;
            if (PhantomRosterTrailerBatch.CurrentId == "pepe") return;
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            showcase.library = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(RosterTrailerBatch.LibraryPath(id));
            if (!showcase.library)
                throw new InvalidOperationException("Prepare roster trailer assets first: " + id);
            showcase.SetRosterCharacter(catalog, id);
        }

        static void ArchiveRosterRecording(string video)
        {
            if (PhantomRosterTrailerBatch.CurrentId != "")
            {
                PhantomRosterTrailerBatch.CompleteRecording(video);
                return;
            }
            if (RosterTrailerBatch.CurrentId == "")
                return;
            string folder = Path.GetDirectoryName(video);
            foreach (string file in new[] { "BomRecording.txt", "BomRecordedCamera.txt", "ShowcaseAudio.wav" })
                File.Copy(PepeShowcaseSetup.Output + "/" + file, folder + "/" + file, true);
            SessionState.SetString("RosterTrailers.Completed", RosterTrailerBatch.CurrentId);
        }
    }
}
