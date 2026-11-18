using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static partial class BomStatusPresentationValidation
{
    private static void Capture(Scene scene, GameManager game, BomArenaHud hud, JObject report)
    {
        var camera = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<Camera>(true))
            .First(c => c.CompareTag("MainCamera"));
        camera.scene = scene;
        camera.enabled = false;
        var canvas = hud.Root.GetComponentInParent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = camera.nearClipPlane + 1;
        var target = new RenderTexture(1280, 720, 24);
        var frame = new Texture2D(1280, 720, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            target.Create();
            camera.targetTexture = target;
            foreach (var effect in Pool(game).Where(t => t.gameObject.activeSelf))
            {
                var system = effect.GetComponent<ParticleSystem>();
                if (system) system.Simulate(.65f, true, true);
            }
            Canvas.ForceUpdateCanvases();
            hud.Reflow();
            hud.SetNotice("");
            CheckPosition(hud, game.uiManager.left, "Fighter A resources");
            CheckPosition(hud, game.uiManager.right, "Fighter B resources");
            camera.Render();
            foreach (var graphic in hud.Root.GetComponentsInChildren<Graphic>())
                if (graphic is BomHudIcon || graphic is BomHudGlow)
                    Check(graphic.canvasRenderer && !graphic.canvasRenderer.cull,
                        "Custom UI graphic has no visible CanvasRenderer: " + graphic.name);
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            frame.Apply();
            var pixels = frame.GetPixels32();
            int lit = pixels.Count(p => p.r > 60 || p.g > 60 || p.b > 60);
            Check(lit > 10000, "Scene/HUD preview rendered no visible output.");
            File.WriteAllBytes(Folder + "/hud-status-preview.png", frame.EncodeToPNG());
            report["preview"] = Folder + "/hud-status-preview.png";
            report["previewLitPixels"] = lit;
        }
        finally
        {
            camera.targetTexture = null;
            RenderTexture.active = previous;
            Object.DestroyImmediate(frame);
            target.Release();
            Object.DestroyImmediate(target);
        }
    }

    private static void CheckPosition(BomArenaHud hud, MemeBattleUI.FighterSlot slot, string name)
    {
        if (hud.ApprovedView != null)
        {
            var card = (RectTransform)hud.ApprovedView.DesignRoot.Find(
                name.StartsWith("Fighter A") ? "Approved fighter A" : "Approved fighter B");
            Check(card && card.rect.width == 805 && card.rect.height == 252,
                "Approved card geometry changed during Canvas resize.");
            return;
        }
        var corners = new Vector3[4];
        ((RectTransform)slot.hpSlider.transform).GetWorldCorners(corners);
        var bottom = hud.Root.InverseTransformPoint(corners[0]);
        var top = hud.Root.InverseTransformPoint(corners[2]);
        var resources = (RectTransform)hud.Root.Find(name);
        Check(Mathf.Abs(resources.anchoredPosition.x - bottom.x) < .1f &&
            Mathf.Abs(resources.anchoredPosition.y - (bottom.y - 4)) < .1f,
            "Resource bars did not follow authored HP after Canvas resize: " + name);
        Check(Mathf.Abs(resources.rect.width - (top.x - bottom.x)) < .1f,
            "Resource bar width does not match authored HP: " + name);
    }
}
