using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        // Editor-only contact review. Synchronous pixel reading is never used by the runtime publisher.
        public static void Capture()
        {
            using var preview = new Preview();
            foreach (var source in preview.Fighters)
            {
                var target = preview.Fighters.Single(f => f != source);
                for (int sequence = 1; sequence <= 2; sequence++)
                {
                    var move = source.lightCombatMoves.Single(m => m.moveName == "KickGroin_Sequence" + sequence);
                    PositionPair(source, target, move);
                    if (!source.ExecuteAttack(move, target, false))
                        throw new System.InvalidOperationException("Could not preview " + move.moveName);
                    var pair = source.SourcePlayback;
                    var scene = source.gameObject.scene;
                    var root = new GameObject("RAGE contact review camera");
                    SceneManager.MoveGameObjectToScene(root, scene);
                    var camera = root.AddComponent<Camera>();
                    camera.scene = scene;
                    camera.enabled = false;
                    camera.orthographic = true;
                    camera.orthographicSize = 2.4f;
                    camera.aspect = 16f / 9;
                    camera.transform.position = new Vector3(0, 2, -8);
                    camera.transform.LookAt(new Vector3(0, 1.8f, 0));
                    foreach (var canvas in scene.GetRootGameObjects()
                        .SelectMany(r => r.GetComponentsInChildren<Canvas>(true))) canvas.enabled = false;
                    var texture = new RenderTexture(960, 540, 24);
                    var pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
                    var previous = RenderTexture.active;
                    try
                    {
                        using var skin = new CombatExpansionPreviewSkin(source.Animator.gameObject,
                            target.Animator.gameObject);
                        pair.EvaluateAt(move.actionDefinition.contacts[0].seconds);
                        skin.Sample();
                        camera.targetTexture = texture;
                        camera.Render();
                        RenderTexture.active = texture;
                        pixels.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                        File.WriteAllBytes("Temp/FrankRetarget/" + move.moveName + "_" + source.name + ".png",
                            pixels.EncodeToPNG());
                    }
                    finally
                    {
                        RenderTexture.active = previous;
                        camera.targetTexture = null;
                        texture.Release();
                        UnityEngine.Object.DestroyImmediate(texture);
                        UnityEngine.Object.DestroyImmediate(pixels);
                        UnityEngine.Object.DestroyImmediate(root);
                        pair.Cancel();
                    }
                }
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void CaptureRageContacts() => BomRageSetup.Capture();
    }
}
