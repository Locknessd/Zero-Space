using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        // Offline Editor-only endpoint review. Never used by the streaming capture pipeline.
        public static void CaptureShortActions()
        {
            using var preview = new Preview();
            var source = preview.Fighters[0];
            var target = preview.Fighters[1];
            var scene = source.gameObject.scene;
            var root = new GameObject("Short action review camera");
            SceneManager.MoveGameObjectToScene(root, scene);
            var camera = root.AddComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 2.25f;
            camera.aspect = 16f / 9;
            camera.transform.position = new Vector3(0, 1.8f, -8);
            camera.transform.LookAt(new Vector3(0, 1.8f, 0));
            foreach (var canvas in scene.GetRootGameObjects()
                .SelectMany(r => r.GetComponentsInChildren<Canvas>(true))) canvas.enabled = false;
            var texture = new RenderTexture(640, 360, 24);
            var pixels = new Texture2D(640, 360, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            Directory.CreateDirectory("Temp/FrankRetarget/ShortActions");
            try
            {
                using var skin = new CombatExpansionPreviewSkin(source.Animator.gameObject, target.Animator.gameObject);
                foreach (var move in source.lightCombatMoves.Where(IsShortAction))
                {
                    PositionPair(source, target, move);
                    if (!source.ExecuteAttack(move, target, false))
                        throw new InvalidOperationException("Cannot preview " + move.moveName);
                    var pair = source.SourcePlayback;
                    try
                    {
                        foreach (bool endpoint in new[] { false, true })
                        {
                            pair.EvaluateAt(endpoint ? pair.Duration : move.actionDefinition.contacts[0].seconds);
                            skin.Sample();
                            camera.targetTexture = texture;
                            camera.Render();
                            RenderTexture.active = texture;
                            pixels.ReadPixels(new Rect(0, 0, 640, 360), 0, 0);
                            File.WriteAllBytes("Temp/FrankRetarget/ShortActions/" + move.moveName +
                                (endpoint ? "_end.png" : "_hit.png"), pixels.EncodeToPNG());
                        }
                    }
                    finally { pair.Cancel(); }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                texture.Release();
                UnityEngine.Object.DestroyImmediate(texture);
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }

    public static partial class FrankRetargetBuilder
    {
        public static void CaptureShortRageActions() => BomRageSetup.CaptureShortActions();
    }
}
