using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using ZeroSpace.Showcase;
using Object = UnityEngine.Object;

namespace FrankRetarget.Editor
{
    [InitializeOnLoad]
    internal static class PepeShowcaseWarmupPreview
    {
        const int Width = 1280;
        const int Height = 720;
        const int Rate = 30;
        static readonly string Output = PepeShowcaseSetup.WarmupReview + "/BOM_Pepe_BoxingIntro.mp4";
        static readonly string Silent = Output + ".silent.mp4";
        const string Key = "PepeShowcase.BoxingIntroPreview";
        static PepeAttackShowcase showcase;
        static RenderTexture target;
        static Texture2D frame;
        static byte[] pixels;
        static Process encoder;
        static int index;
        static bool locked;
        static int previousCaptureRate;
        static int previousTargetRate;
        static bool previousBackground;
        static string Encoder => EditorPrefs.GetString("ZeroSpace.Showcase.FFmpeg",
            ".git/codex-ko/20261010/ffmpeg/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe");

        static PepeShowcaseWarmupPreview()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state == PlayModeStateChange.ExitingPlayMode && showcase) Cleanup();
                if (state == PlayModeStateChange.EnteredEditMode) SessionState.SetBool(Key, false);
            };
        }

        public static void Begin()
        {
            if (showcase || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Record the intro from Edit mode.");
            if (!File.Exists(Encoder)) throw new FileNotFoundException("FFmpeg is missing.", Encoder);
            Directory.CreateDirectory(PepeShowcaseSetup.WarmupReview);
            SessionState.SetBool(Key, true);
            try
            {
                PepeShowcasePlayCheck.BeginRecording(PepeShowcaseSetup.BomScenePath);
                Status("STARTING isolated Play mode introduction capture.");
            }
            catch
            {
                SessionState.SetBool(Key, false);
                throw;
            }
        }

        internal static bool TryStart(PepeAttackShowcase owner)
        {
            if (!SessionState.GetBool(Key, false)) return false;
            try
            {
                EditorApplication.LockReloadAssemblies();
                AssetDatabase.DisallowAutoRefresh();
                locked = true;
                showcase = owner;
                previousCaptureRate = Time.captureFramerate;
                previousTargetRate = Application.targetFrameRate;
                previousBackground = Application.runInBackground;
                Time.captureFramerate = Rate;
                Application.targetFrameRate = Rate;
                Application.runInBackground = true;
                showcase.showControls = false;
                showcase.loop = false;
                showcase.director.output.aspect = Width / (float)Height;
                showcase.Restart();
                target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                target.Create();
                frame = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                pixels = new byte[Width * Height * 3];
                showcase.director.output.targetTexture = target;
                encoder = StartEncoder("-y -loglevel error -f rawvideo -pixel_format rgb24 " +
                    "-video_size 1280x720 -framerate 30 -i pipe:0 -vf vflip -an " +
                    "-c:v libx264 -preset fast -crf 20 -pix_fmt yuv420p -movflags +faststart " + Quote(Silent), true);
                index = 0;
                Status("RECORDING 0 / 510");
                EditorWindow.GetWindow(typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView")).Focus();
                showcase.CaptureRenderedFrames(Rate, CaptureFrame);
                return true;
            }
            catch
            {
                Cleanup();
                throw;
            }
        }

        static bool CaptureFrame()
        {
            try
            {
                var previous = RenderTexture.active;
                try
                {
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                    frame.GetRawTextureData<byte>().CopyTo(pixels);
                }
                finally
                {
                    RenderTexture.active = previous;
                }
                encoder.StandardInput.BaseStream.Write(pixels, 0, pixels.Length);
                index++;
                if (index % Rate == 0) Status("RECORDING " + index + " / 510");
                if (index < 17 * Rate) return true;
                Complete();
                return false;
            }
            catch (Exception error)
            {
                Status("FAIL " + error);
                Cleanup();
                UnityEngine.Debug.LogException(error);
                PepeShowcasePlayCheck.Finish("FAIL boxing introduction capture: " + error);
                return false;
            }
        }

        static void Complete()
        {
            encoder.StandardInput.Close();
            if (!encoder.WaitForExit(30000) || encoder.ExitCode != 0)
                throw new InvalidOperationException("Intro encoder failed: " + encoder.StandardError.ReadToEnd());
            encoder.Dispose();
            encoder = null;
            const string audio = "GeneratedAssets/CharacterTrailers/mankey/ShowcaseAudio.wav";
            if (File.Exists(audio))
            {
                using (var mux = StartEncoder("-y -loglevel error -i " + Quote(Silent) + " -i " + Quote(audio) +
                    " -map 0:v:0 -map 1:a:0 -t 17 -c:v copy -c:a aac -b:a 192k -movflags +faststart " +
                    Quote(Output), false))
                    if (!mux.WaitForExit(30000) || mux.ExitCode != 0)
                        throw new InvalidOperationException("Intro audio mux failed.");
                File.Delete(Silent);
            }
            else
            {
                File.Copy(Silent, Output, true);
                File.Delete(Silent);
            }
            Cleanup();
            SessionState.SetBool(Key, false);
            Status("COMPLETE 17s boxing introduction, actual Play mode, 1280x720 / 30 fps.\n" +
                Path.GetFullPath(Output));
            PepeShowcasePlayCheck.Finish("PASS 510 introduction frames captured after actual Unity rendering.");
        }

        static Process StartEncoder(string arguments, bool pipe)
        {
            var process = new Process
            {
                StartInfo = new ProcessStartInfo(Encoder, arguments)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardInput = pipe,
                    RedirectStandardError = true
                }
            };
            process.Start();
            return process;
        }

        static string Quote(string path) => "\"" + Path.GetFullPath(path) + "\"";
        static void Status(string value) =>
            File.WriteAllText(PepeShowcaseSetup.WarmupReview + "/PreviewStatus.txt", value);

        static void Cleanup()
        {
            if (encoder != null)
            {
                if (!encoder.HasExited) encoder.Kill();
                encoder.Dispose();
            }
            encoder = null;
            if (showcase)
            {
                showcase.director.output.targetTexture = null;
                Time.captureFramerate = previousCaptureRate;
                Application.targetFrameRate = previousTargetRate;
                Application.runInBackground = previousBackground;
            }
            if (target) Object.DestroyImmediate(target);
            if (frame) Object.DestroyImmediate(frame);
            target = null;
            frame = null;
            pixels = null;
            showcase = null;
            if (locked)
            {
                AssetDatabase.AllowAutoRefresh();
                EditorApplication.UnlockReloadAssemblies();
            }
            locked = false;
        }

        internal static bool Abort()
        {
            if (!SessionState.GetBool(Key, false)) return false;
            Status("FAIL introduction recording interrupted.");
            Cleanup();
            SessionState.SetBool(Key, false);
            return true;
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void PreviewBomBoxingStartup() => PepeShowcaseWarmupPreview.Begin();
    }
}
