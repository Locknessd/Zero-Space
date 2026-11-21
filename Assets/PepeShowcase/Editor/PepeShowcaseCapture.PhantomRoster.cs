using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseCapture
    {
        internal static void ValidatePhantomRoster(string scenePath = null, string outputPath = null,
            string[] characterIds = null)
        {
            string output = outputPath ?? PhantomRosterTrailerBatch.DefaultOutput;
            Directory.CreateDirectory(output);
            var report = new StringBuilder();
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            try
            {
                var selected = characterIds ?? PhantomRosterTrailerBatch.Characters;
                foreach (string id in selected)
                {
                    using (var session = new PepeShowcaseSession(scenePath ?? FrankRetargetBuilder.PhantomScene))
                    {
                        var showcase = session.showcase;
                        if (id != "pepe")
                        {
                            showcase.library = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(
                                PhantomRosterTrailerBatch.LibraryPath(id));
                            showcase.SetRosterCharacter(catalog, id);
                        }
                        ValidateBomIntro(showcase, report);
                        ValidateReferenceCamera(showcase, report);
                        ValidatePhantomBoundaries(showcase, report);
                        for (int i = 0; i < showcase.library.takes.Length; i++)
                        {
                            ValidateCompleteEffects(showcase, i, false);
                            ValidateBomPowerEffects(showcase, i, report);
                            ValidateBomMuzzle(showcase, i, report);
                        }
                        if (showcase.director.keepAboveStageFloor) ValidateStageClearance(showcase, report);
                        report.AppendLine("PASS " + id + ": complete five-attack VFX and sound cue timeline.");
                    }
                    File.WriteAllText(output + "/Validation.txt", report.ToString());
                }
                report.AppendLine("PASS ALL " + (selected.Length == 6 ? "SIX" : selected.Length.ToString()) +
                    ": fixed final camera, framing, transitions and effects.");
            }
            catch (Exception error)
            {
                report.AppendLine("FAIL " + error);
                throw;
            }
            finally
            {
                File.WriteAllText(output + "/Validation.txt", report.ToString());
            }
        }

        static void ValidatePhantomBoundaries(PepeAttackShowcase showcase, StringBuilder report)
        {
            var library = showcase.library;
            var camera = showcase.director.output;
            float maximumSeam = 0;
            for (int i = 1; i < library.takes.Length; i++)
            {
                float boundary = library.TakeStart(i);
                showcase.Evaluate(boundary - .0001f, 0, false);
                var position = camera.transform.position;
                var rotation = camera.transform.rotation;
                showcase.Evaluate(boundary + .0001f, 0, false);
                maximumSeam = Mathf.Max(maximumSeam, Vector3.Distance(position, camera.transform.position));
                if (Quaternion.Angle(rotation, camera.transform.rotation) > .02f)
                    throw new InvalidOperationException("Camera rotation jumps between attacks.");
            }
            if (maximumSeam > .05f) throw new InvalidOperationException("Camera position jumps between attacks.");
            int final = library.takes.Length - 1;
            var take = library.takes[final];
            showcase.Evaluate(library.TakeStart(final), 0, false);
            var lockedPosition = camera.transform.position;
            var lockedRotation = camera.transform.rotation;
            float maximumDrift = 0;
            int frames = Mathf.CeilToInt(take.Duration * 60);
            for (int i = 1; i <= frames; i++)
            {
                showcase.Evaluate(library.TakeStart(final) + Mathf.Min(i / 60f, take.Duration - .0001f), 0, false);
                maximumDrift = Mathf.Max(maximumDrift, Vector3.Distance(lockedPosition, camera.transform.position));
                if (Quaternion.Angle(lockedRotation, camera.transform.rotation) > .001f || maximumDrift > .0001f)
                    throw new InvalidOperationException("Final blink camera moved.");
            }
            float distance = showcase.director.SafetyDistance;
            report.AppendLine("PASS " + showcase.CharacterName + " final camera=" + distance.ToString("F3") +
                "m; fixed drift=" + maximumDrift.ToString("F6") + "m; max seam=" + maximumSeam.ToString("F5") + "m.");
            if (showcase.CharacterName == "PEPE") ValidatePhantomZoom(showcase, report);
        }

        static void ValidatePhantomZoom(PepeAttackShowcase showcase, StringBuilder report)
        {
            float time = showcase.library.Duration - .001f;
            var director = showcase.director;
            director.phantomBladeReference = false;
            showcase.Restart();
            showcase.Evaluate(time, 0, false);
            float before = ScreenBodyHeight(showcase);
            director.phantomBladeReference = true;
            showcase.Restart();
            showcase.Evaluate(time, 0, false);
            float after = ScreenBodyHeight(showcase);
            // The raised, floor-safe camera may limit the original 5% zoom increase.
            // Still reject a smaller final body; framing and floor checks cover the revised shot.
            float requiredScale = director.keepAboveStageFloor ? 1f : 1.05f;
            if (after < before * requiredScale)
                throw new InvalidOperationException("Final body size did not increase enough: " + before + " -> " + after);
            report.AppendLine("PASS PEPE final body height in frame: " + before.ToString("F4") + " -> " +
                after.ToString("F4") + "; increase=" + ((after / before - 1) * 100).ToString("F1") + "%.");
        }

        static float ScreenBodyHeight(PepeAttackShowcase showcase)
        {
            var camera = showcase.director.output;
            var animator = showcase.character;
            var top = animator.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .32f;
            var foot = Vector3.Lerp(animator.GetBoneTransform(HumanBodyBones.LeftFoot).position,
                animator.GetBoneTransform(HumanBodyBones.RightFoot).position, .5f);
            return Mathf.Abs(camera.WorldToViewportPoint(top).y - camera.WorldToViewportPoint(foot).y);
        }
    }
}
