using System;
using System.IO;
using UnityEditor;

namespace FrankRetarget.Editor
{
    [InitializeOnLoad]
    internal static class PepeCameraPreview
    {
        const string Key = "PepeShowcase.PhantomCameraPreview";
        internal static bool Active => SessionState.GetBool(Key, false);
        internal static string Destination => FrankRetargetBuilder.PhantomReview + "/BOM_Pepe_PhantomCamera.mp4";

        static PepeCameraPreview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
            };
        }

        internal static void Begin()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Start the Pepe camera preview from Edit mode.");
            Directory.CreateDirectory(FrankRetargetBuilder.PhantomReview);
            SessionState.SetBool(Key, true);
            try
            {
                PepeShowcasePlayCheck.BeginRecording(FrankRetargetBuilder.PhantomScene);
            }
            catch
            {
                SessionState.SetBool(Key, false);
                throw;
            }
        }

        internal static void Archive()
        {
            if (!Active) return;
            foreach (string file in new[] { "BomRecording.txt", "BomRecordedCamera.txt", "ShowcaseAudio.wav" })
                File.Copy(PepeShowcaseSetup.Output + "/" + file,
                    FrankRetargetBuilder.PhantomReview + "/" + file, true);
        }
    }

    public static partial class PepeShowcaseCapture
    {
        internal static void ValidatePhantomCamera() =>
            ValidateCompilation(FrankRetargetBuilder.PhantomScene, "/PhantomCameraPreview/Validation.txt");
    }
}
