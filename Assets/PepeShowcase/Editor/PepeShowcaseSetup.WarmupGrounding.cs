using System.IO;
using UnityEditor;
using UnityEngine;
using FrankRetarget;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseSetup
    {
        // Standing warmups use the soles, so an accessory or tail cannot lift the feet.
        static void BakeBoxingStartupFloors()
        {
            var catalog = AssetDatabase.LoadAssetAtPath<BattleCharacterCatalog>(
                "Assets/Characters/BattleRoster/BattleCharacters.asset");
            foreach (var entry in catalog.characters)
            {
                string path = entry.id == "pepe" ? Root + "/BomPepeTrailerLibrary.asset"
                    : RosterTrailerBatch.LibraryPath(entry.id);
                var library = AssetDatabase.LoadAssetAtPath<PepeShowcaseLibrary>(path);
                library.startupGrounding = null;
                using (var session = new PepeShowcaseSession(BomScenePath))
                {
                    var showcase = session.showcase;
                    if (entry.id != "pepe")
                    {
                        showcase.library = library;
                        showcase.SetRosterCharacter(catalog, entry.id);
                    }
                    var probe = new BattleRosterFloorProbe(showcase.character, true);
                    float duration = library.startupAnimation.length;
                    int intervals = Mathf.CeilToInt(duration * 240);
                    var lifts = new float[intervals + 1];
                    for (int frame = 0; frame <= intervals; frame++)
                    {
                        float time = duration * frame / intervals;
                        showcase.Evaluate(BomTrailerIntro.TitleEnd + time / .72f, 0, false);
                        lifts[frame] = showcase.character.transform.position.y + .008f - probe.Minimum();
                    }
                    string floorPath = Root + "/Animations/" + Path.GetFileNameWithoutExtension(path) +
                        "_StartupFloor.asset";
                    var grounding = AssetDatabase.LoadAssetAtPath<FrankPairGrounding>(floorPath);
                    if (!grounding)
                    {
                        grounding = ScriptableObject.CreateInstance<FrankPairGrounding>();
                        AssetDatabase.CreateAsset(grounding, floorPath);
                    }
                    grounding.tracks = new[] { new FrankPairGrounding.Track
                    {
                        avatar = showcase.character.avatar,
                        duration = duration,
                        lift = lifts
                    } };
                    library.startupGrounding = grounding;
                    EditorUtility.SetDirty(grounding);
                    EditorUtility.SetDirty(library);
                }
            }
        }
    }
}
