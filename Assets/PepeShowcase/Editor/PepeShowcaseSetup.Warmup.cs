using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using ZeroSpace.Showcase;
using Object = UnityEngine.Object;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseSetup
    {
        internal const string WarmupClipPath = Root + "/Animations/BOM_ShadowBoxingWarmup.anim";
        internal const string WarmupReview = "GeneratedAssets/PepeShowcase/BoxingIntro";
        const string PunchesPath = "Assets/Selected/FightingAnimsetPro/Animations/KB_Punches.fbx";

        internal static void ConfigureBoxingStartup(PepeShowcaseLibrary library)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(WarmupClipPath);
            if (!clip)
            {
                var source = AssetDatabase.LoadAllAssetsAtPath(PunchesPath).OfType<AnimationClip>()
                    .Single(c => c.name == "KB_p_OneTwoThree");
                if (!source.isHumanMotion) throw new InvalidOperationException("Use a Humanoid boxing clip.");
                Directory.CreateDirectory(Root + "/Animations");
                AssetDatabase.Refresh();
                clip = Object.Instantiate(source);
                clip.name = "BOM Shadow Boxing Warmup";
                clip.events = Array.Empty<AnimationEvent>();
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                settings.loopBlend = true;
                settings.loopBlendOrientation = true;
                settings.loopBlendPositionXZ = true;
                settings.loopBlendPositionY = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                AssetDatabase.CreateAsset(clip, WarmupClipPath);
            }
            library.startupAnimation = clip;
            // This sets the warmup speed. The intro clamps playback after one pass.
            library.startupPoseSeconds = (BomTrailerIntro.FreezeStart - BomTrailerIntro.TitleEnd) * .72f;
            EditorUtility.SetDirty(library);
        }

        [MenuItem("Tools/Pepe Showcase/Use boxing warmup for all BOM introductions")]
        public static void InstallBoxingStartup()
        {
            Directory.CreateDirectory(WarmupReview);
            var libraries = AssetDatabase.FindAssets("t:PepeShowcaseLibrary", new[] { Root })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>).Where(l => l && l.bomTrailer).ToArray();
            if (libraries.Length == 0) throw new InvalidOperationException("No BOM trailer libraries found.");
            foreach (var library in libraries)
            {
                string path = AssetDatabase.GetAssetPath(library);
                string backup = WarmupReview + "/Before/" + path;
                if (!File.Exists(backup))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(path, backup);
                }
                ConfigureBoxingStartup(library);
            }
            BakeBoxingStartupFloors();
            AssetDatabase.SaveAssets();
            File.WriteAllText(WarmupReview + "/Installation.txt", "Installed boxing startup for " +
                libraries.Length + " BOM libraries.\nClip: " + WarmupClipPath + "\n");
            ValidateBoxingStartup();
        }

        public static void ValidateBoxingStartup()
        {
            var report = new StringBuilder();
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            foreach (var entry in catalog.characters)
            using (var session = new PepeShowcaseSession(BomScenePath))
            {
                var showcase = session.showcase;
                if (entry.id != "pepe")
                {
                    showcase.library = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(
                        RosterTrailerBatch.LibraryPath(entry.id));
                    showcase.SetRosterCharacter(catalog, entry.id);
                }
                var clip = showcase.library.startupAnimation;
                if (!clip || AssetDatabase.GetAssetPath(clip) != WarmupClipPath)
                    throw new InvalidOperationException("Missing boxing warmup for " + entry.id);
                showcase.Restart();
                Vector3 origin = showcase.character.transform.position;
                var right = showcase.character.GetBoneTransform(HumanBodyBones.RightHand);
                var left = showcase.character.GetBoneTransform(HumanBodyBones.LeftHand);
                var probe = new BattleRosterFloorProbe(showcase.character, true);
                var initialRight = right.position;
                var initialLeft = left.position;
                float travel = 0;
                float minFloor = float.PositiveInfinity;
                float previousSample = -1;
                var intro = showcase.GetComponent<BomTrailerIntro>();
                for (int frame = 0; frame <= 120; frame++)
                {
                    float time = BomTrailerIntro.TitleEnd +
                        (BomTrailerIntro.FreezeStart - BomTrailerIntro.TitleEnd) * frame / 120;
                    showcase.Evaluate(time, 0, false);
                    if (intro.SampleTime + .0001f < previousSample || intro.SampleTime >= clip.length)
                        throw new InvalidOperationException("Boxing startup replayed: " + entry.id);
                    previousSample = intro.SampleTime;
                    travel = Mathf.Max(travel, Vector3.Distance(initialRight, right.position),
                        Vector3.Distance(initialLeft, left.position));
                    minFloor = Mathf.Min(minFloor, probe.Minimum());
                    if (Vector3.Distance(origin, showcase.character.transform.position) > .0001f)
                        throw new InvalidOperationException("Boxing startup moved off its mark: " + entry.id);
                }
                if (travel < .15f) throw new InvalidOperationException("Startup fists do not move: " + entry.id);
                if (minFloor < -.005f || minFloor > .02f)
                    throw new InvalidOperationException("Startup feet do not meet the floor: " + entry.id + " " + minFloor);
                float completedAt = BomTrailerIntro.TitleEnd + clip.length / .72f + .02f;
                showcase.Evaluate(completedAt, 0, false);
                Vector3 heldRight = right.position;
                Vector3 heldLeft = left.position;
                float holdDrift = 0;
                for (float time = completedAt + .1f; time < BomTrailerIntro.FreezeStart; time += .2f)
                {
                    showcase.Evaluate(time, 0, false);
                    holdDrift = Mathf.Max(holdDrift, Vector3.Distance(heldRight, right.position),
                        Vector3.Distance(heldLeft, left.position));
                }
                if (holdDrift > .0001f)
                    throw new InvalidOperationException("Boxing startup did not stop after one pass: " + entry.id);
                showcase.Evaluate(BomTrailerIntro.FreezeStart + .1f, 0, false);
                Vector3 frozen = right.position;
                Vector3 camera = showcase.director.output.transform.position;
                showcase.Evaluate(BomTrailerIntro.FadeStart - .1f, 0, false);
                if (Vector3.Distance(frozen, right.position) > .0001f ||
                    Vector3.Distance(camera, showcase.director.output.transform.position) > .0001f)
                    throw new InvalidOperationException("Reveal pose/camera drift: " + entry.id);
                SaveBoxingFrame(showcase, WarmupReview + "/" + entry.id + "_reveal.png");
                showcase.Evaluate(BomTrailerIntro.TitleEnd + .5f, 0, false);
                SaveBoxingFrame(showcase, WarmupReview + "/" + entry.id + "_punch.png");
                report.AppendLine(entry.id + ": one pass; fist travel=" + travel + "m; final pose drift=" + holdDrift +
                    "m; minimum sole height=" + minFloor + "m; fixed root and frozen reveal PASS.");
            }
            report.Insert(0, "PASS single-pass boxing startup for all 6 characters.\n");
            File.WriteAllText(WarmupReview + "/Validation.txt", report.ToString());
        }

        internal static void SaveBoxingFrame(PepeAttackShowcase showcase, string path)
        {
            var camera = showcase.director.output;
            var target = new RenderTexture(1280, 720, 24);
            var pixels = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            var previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0, false);
                pixels.Apply();
                File.WriteAllBytes(path, pixels.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(pixels);
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void InstallBomBoxingStartup() => PepeShowcaseSetup.InstallBoxingStartup();
        public static void ValidateBomBoxingStartup() => PepeShowcaseSetup.ValidateBoxingStartup();
    }
}
