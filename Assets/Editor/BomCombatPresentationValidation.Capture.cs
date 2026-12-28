using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        private static void CaptureCombatHud(GameManager game, BomArenaHud hud, string label)
        {
            var scene = game.gameObject.scene;
            var cameraRoot = new GameObject("Offline combat HUD review camera");
            SceneManager.MoveGameObjectToScene(cameraRoot, scene);
            var camera = cameraRoot.AddComponent<Camera>();
            camera.scene = scene;
            camera.enabled = false;
            camera.orthographic = true;
            camera.orthographicSize = 2.8f;
            camera.transform.position = new Vector3(0, 2, -9);
            camera.transform.LookAt(new Vector3(0, 1.8f, 0));
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.025f, .04f, .06f);
            var canvas = hud.Root.GetComponentInParent<Canvas>();
            var originalMode = canvas.renderMode;
            var originalCamera = canvas.worldCamera;
            var previous = RenderTexture.active;
            try
            {
                foreach (var size in new[] { new Vector2Int(1920, 1080), new Vector2Int(1280, 720),
                    new Vector2Int(854, 480) })
                {
                    var target = new RenderTexture(size.x, size.y, 24);
                    var image = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
                    try
                    {
                        camera.targetTexture = target;
                        canvas.renderMode = RenderMode.ScreenSpaceCamera;
                        canvas.worldCamera = camera;
                        canvas.planeDistance = 1;
                        var scaler = canvas.GetComponent<CanvasScaler>();
                        if (scaler) scaler.enabled = false;
                        canvas.scaleFactor = size.x / 1920f;
                        Canvas.ForceUpdateCanvases();
                        hud.Reflow();
                        camera.Render();
                        RenderTexture.active = target;
                        // Diagnostic-only screenshot. The production AsyncGPUReadback path is untouched.
                        image.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
                        File.WriteAllBytes(CombatReview + label + "-" + size.x + "x" + size.y + ".png",
                            image.EncodeToPNG());
                        CheckCombat(hud.ApprovedView.DesignRoot.rect.width == 1920,
                            "HUD uses 1920x1080 design space at every capture size");
                    }
                    finally
                    {
                        RenderTexture.active = previous;
                        camera.targetTexture = null;
                        target.Release();
                        Object.DestroyImmediate(target);
                        Object.DestroyImmediate(image);
                    }
                }
            }
            finally
            {
                canvas.renderMode = originalMode;
                canvas.worldCamera = originalCamera;
                Object.DestroyImmediate(cameraRoot);
            }
        }
    }
}
