using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class BomRageSetup
    {
        // Editor-only render review; synchronous pixel reading is not used by the live video capture.
        static void CaptureOpening(Canvas canvas, BomMatchStartBanner banner, string label)
        {
            var root = new GameObject("Opening review camera");
            SceneManager.MoveGameObjectToScene(root, canvas.gameObject.scene);
            var camera = root.AddComponent<Camera>();
            camera.scene = canvas.gameObject.scene;
            camera.enabled = false;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.035f, .055f, .085f);
            camera.transform.position = new Vector3(0, 2, -8);
            camera.transform.LookAt(new Vector3(0, 1.8f, 0));
            var target = new RenderTexture(960, 540, 24);
            var pixels = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = camera;
                canvas.planeDistance = 1;
                canvas.scaleFactor = .5f;
                Canvas.ForceUpdateCanvases();
                camera.Render();
                RenderTexture.active = target;
                pixels.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                Directory.CreateDirectory("Temp/FrankRetarget/Opening");
                File.WriteAllBytes("Temp/FrankRetarget/Opening/" + label + ".png", pixels.EncodeToPNG());
            }
            finally
            {
                RenderTexture.active = previous;
                canvas.worldCamera = null;
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                camera.targetTexture = null;
                target.Release();
                UnityEngine.Object.DestroyImmediate(target);
                UnityEngine.Object.DestroyImmediate(pixels);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
