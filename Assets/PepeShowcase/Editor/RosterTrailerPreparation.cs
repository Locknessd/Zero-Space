using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static class RosterTrailerPreparation
    {
        static IEnumerator preparation;
        static readonly StringBuilder Report = new StringBuilder();

        [MenuItem("Tools/Pepe Showcase/Prepare five roster trailers")]
        public static void Begin()
        {
            if (preparation != null || EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Prepare trailers in Edit mode.");
            Directory.CreateDirectory(RosterTrailerBatch.AssetsRoot);
            Directory.CreateDirectory(RosterTrailerBatch.Output);
            AssetDatabase.Refresh();
            Report.Clear();
            File.WriteAllText(RosterTrailerBatch.Output + "/Preparation.txt", "RUNNING\n");
            EditorApplication.LockReloadAssemblies();
            preparation = Prepare();
            EditorApplication.update += Advance;
        }

        static void Advance()
        {
            try
            {
                if (preparation.MoveNext())
                    return;
                AssetDatabase.SaveAssets();
                Report.Insert(0, "PASS five calibrated character trailer libraries.\n");
            }
            catch (Exception error)
            {
                Report.Insert(0, "FAIL " + error + "\n");
                UnityEngine.Debug.LogException(error);
            }
            ((IDisposable)preparation).Dispose();
            preparation = null;
            EditorApplication.update -= Advance;
            File.WriteAllText(RosterTrailerBatch.Output + "/Preparation.txt", Report.ToString());
            EditorApplication.UnlockReloadAssemblies();
        }

        static IEnumerator Prepare()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            var original = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(
                "Assets/PepeShowcase/BomPepeTrailerLibrary.asset");
            foreach (string id in RosterTrailerBatch.Characters)
            {
                var library = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(RosterTrailerBatch.LibraryPath(id));
                if (!library)
                {
                    library = UnityEngine.Object.Instantiate(original);
                    library.name = "BOM " + catalog.Find(id).displayName;
                    AssetDatabase.CreateAsset(library, RosterTrailerBatch.LibraryPath(id));
                }
                using (var session = new PepeShowcaseSession(PepeShowcaseSetup.BomScenePath))
                {
                    var showcase = session.showcase;
                    showcase.library = library;
                    showcase.SetRosterCharacter(catalog, id);
                    for (int takeIndex = 0; takeIndex < library.takes.Length; takeIndex++)
                    {
                        var take = library.takes[takeIndex];
                        take.grounding = null;
                        showcase.PlayTake(takeIndex);
                        var probe = new BattleRosterFloorProbe(showcase.character);
                        float duration = take.sourceStartSeconds + take.Duration;
                        int intervals = Mathf.CeilToInt(duration * 120);
                        var lifts = new float[intervals + 1];
                        float maximumGrip = 0;
                        for (int sample = 0; sample <= intervals; sample++)
                        {
                            float seconds = Mathf.Clamp(duration * sample / intervals - take.sourceStartSeconds,
                                0, take.Duration);
                            showcase.SampleAttackPose(seconds);
                            lifts[sample] = Mathf.Max(0, -probe.Minimum() + .008f);
                            if (seconds > library.entryBlendSeconds + .01f)
                                foreach (var limb in showcase.Actor.Pose.limbs.Where(l => l.alignGrip))
                                    maximumGrip = Mathf.Max(maximumGrip,
                                        Vector3.Distance(limb.TargetGrip, limb.SourceGrip));
                        }
                        if (maximumGrip > .04f)
                            throw new Exception(id + "/" + take.title + " weapon grip gap=" + maximumGrip);
                        var envelope = new float[lifts.Length];
                        for (int sample = 0; sample < lifts.Length; sample++)
                            for (int near = Mathf.Max(0, sample - 2);
                                near <= Mathf.Min(lifts.Length - 1, sample + 2); near++)
                                envelope[sample] = Mathf.Max(envelope[sample], lifts[near]);
                        string path = RosterTrailerBatch.AssetsRoot + "/" + id + "_" + takeIndex + "_Floor.asset";
                        var grounding = AssetDatabase.LoadAssetAtPath<FrankPairGrounding>(path);
                        if (!grounding)
                        {
                            grounding = ScriptableObject.CreateInstance<FrankPairGrounding>();
                            AssetDatabase.CreateAsset(grounding, path);
                        }
                        grounding.tracks = new[] { new FrankPairGrounding.Track
                        {
                            avatar = showcase.character.avatar,
                            duration = duration,
                            lift = envelope
                        } };
                        take.grounding = grounding;
                        EditorUtility.SetDirty(grounding);
                        EditorUtility.SetDirty(library);
                        Report.AppendLine(id + "/" + take.title + " grip=" + maximumGrip +
                            "m; cues=" + take.cues.Length + "; samples=" + lifts.Length);
                        File.WriteAllText(RosterTrailerBatch.Output + "/Preparation.txt", "RUNNING\n" + Report);
                        yield return null;
                    }
                }
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void PrepareRosterCharacterTrailers() => RosterTrailerPreparation.Begin();
    }
}
