using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public static class BomApprovedHudValidation
{
    private const string Folder = "Temp/BomPresentationUpgrade";
    private static int checks;

    [MenuItem("Tools/Streaming/BOM/Validate Supplied Approved HUD")]
    public static void Validate()
    {
        checks = 0;
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var game = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<GameManager>(true))
                .Single();
            var oldSlider = game.uiManager.left.hpSlider;
            var state = new BomBattleState();
            state.Reset("approved-ui-review", 1000000);
            state.A.Hp = 760200;
            state.B.Hp = 714800;
            state.A.Block = 325000;
            state.B.Block = 276000;
            state.A.Energy = 68;
            state.B.Energy = 41;
            state.A.Level = 2;
            state.B.Rescues = 2;
            state.TurnNo = 9;
            state.A.Status = Status("BURN", "POISON", "BLEED", "BLIND");
            state.B.Status = Status("CRIT", "ANTI_HEAL");
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            hud.Initialize(game, game.uiManager, state);
            Require(hud.ApprovedView != null, "Approved UI asset was not installed.");
            var skin = hud.ApprovedView.Skin;
            Require(skin.schemaVersion == 2 && skin.sprites.Length == 50, "Expected the exact v2 sprite manifest.");
            foreach (var item in skin.sprites)
            {
                Require(item.sprite && item.sprite.rect.size == item.logicalSize * 2 &&
                    Mathf.Abs(item.sprite.pixelsPerUnit - 200) < .01f, "Incorrect source/logical ratio: " + item.key);
            }
            foreach (string kind in BomEffectPresentation.Known.Concat(new[] {
                "ARMOR_PIERCE", "SHIELD_BREAK", "ENERGY_GAIN", "CRITICAL_HIT", "HEAL", "BLOCK",
                "REVIVED", "ULTIMATE READY", "STUN", "MISS" }))
                Require(skin.StatusIcon(kind) && AssetDatabase.GetAssetPath(skin.StatusIcon(kind))
                    .StartsWith("Assets/Sprites/newUI/"), "Missing supplied status icon: " + kind);
            Require(game.uiManager.left.hpSlider == oldSlider &&
                Mathf.Abs(oldSlider.value - .7602f) < .0001f, "Legacy HP binding/data changed.");
            Require(!game.uiManager.left.damageText || game.uiManager.left.damageText.enabled,
                "Approved skin disabled combat damage popups.");
            var design = hud.ApprovedView.DesignRoot;
            var text = design.GetComponentsInChildren<Text>().Select(label => label.text).ToArray();
            Require(text.Contains("7,602 / 10,000") && text.Contains("7,148 / 10,000"), "HP values were baked/wrong.");
            Require(text.Contains("SHIELD 3,250") && text.Contains("ULT 68/100  LV 2"), "Resource values incorrect.");
            var rescueCount = design.Find("Approved fighter B/Rescue panel/Rescue count").GetComponent<Text>();
            Require(text.Contains("TURN 9") && rescueCount.text == "2", "Turn/rescue values incorrect.");
            Require(rescueCount.rectTransform.rect.width >= rescueCount.preferredWidth,
                "Rescue number is clipped by its caption.");
            var header = (RectTransform)design.Find("Approved fighter A/Name panel");
            Require(header.sizeDelta == new Vector2(600, 52), "Nameplate was squeezed.");
            var hpCrop = (RectTransform)design.Find("Approved fighter A/HP bar/HP crop");
            Require(Mathf.Abs(hpCrop.rect.width - 576 * .7602f) < .01f, "HP fill region does not match HP.");
            var hpImage = (RectTransform)hpCrop.Find("HP fill");
            Require(hpImage.sizeDelta == new Vector2(600, 56), "The fill sprite was stretched with its value.");
            foreach (var label in design.GetComponentsInChildren<Text>())
                Require(label.fontStyle != FontStyle.Italic && label.fontStyle != FontStyle.BoldAndItalic,
                    "Unwanted italic text: " + label.name);
            foreach (var statusRoot in design.GetComponentsInChildren<RectTransform>()
                .Where(rect => rect.name == "Status labels"))
                Require(statusRoot.anchoredPosition.y >= 128, "Status chips overlap the FE control safe area.");
            var chips = design.GetComponentsInChildren<Image>().Where(image => image.name == "Status badge").ToArray();
            Require(chips.Length == 6, "World VFX cap incorrectly truncated HUD statuses.");
            foreach (var chip in chips)
            {
                Require(chip.sprite && AssetDatabase.GetAssetPath(chip.sprite).Contains("status_chips"),
                    "Status chip did not use the supplied artwork.");
                Require(chip.GetComponentsInChildren<Image>().Any(image => image.name == "Supplied status icon" &&
                    image.sprite), "A status icon is missing.");
            }
            Require(!game.uiManager.knockout.Pending, "HUD triggered gameplay KO.");
            hud.SetNotice("");
            var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                .First(c => c.CompareTag("MainCamera"));
            camera.scene = scene;
            var canvas = hud.Root.GetComponentInParent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + 1;
            foreach (var size in new[] { new Vector2Int(2560, 1440), new Vector2Int(1920, 1080),
                new Vector2Int(960, 540) })
                Render(camera, hud, size);
            state.A.Hp = 0;
            state.A.Block = 0;
            state.A.Condition = "KO";
            hud.Refresh();
            Require(oldSlider.value == 0 && !game.uiManager.knockout.Pending,
                "Zero-HP presentation affected gameplay KO ownership.");
            state.Reset("next-ui-match", 1000000);
            hud.ClearEffects();
            hud.Refresh();
            Require(!design.GetComponentsInChildren<Image>().Any(image => image.name == "Status badge"),
                "Old status chip persisted into the next match.");
            report["status"] = "PASS";
            report["checks"] = checks;
            report["previews"] = new JArray("approved-ui-2560x1440.png", "approved-ui-1920x1080.png",
                "approved-ui-960x540.png");
            Debug.Log("[BOM Approved HUD] PASS: " + checks + " scene/data/render checks.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogError("[BOM Approved HUD] " + exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/approved-ui-validation.json", report.ToString());
        }
    }

    private static void Render(Camera camera, BomArenaHud hud, Vector2Int size)
    {
        var target = new RenderTexture(size.x, size.y, 24);
        var frame = new Texture2D(size.x, size.y, TextureFormat.RGB24, false);
        var previous = RenderTexture.active;
        try
        {
            target.Create();
            camera.targetTexture = target;
            Canvas.ForceUpdateCanvases();
            hud.Reflow();
            camera.Render();
            RenderTexture.active = target;
            frame.ReadPixels(new Rect(0, 0, size.x, size.y), 0, 0);
            frame.Apply();
            Require(frame.GetPixels32().Count(p => p.r > 60 || p.g > 60 || p.b > 60) > size.x * size.y / 10,
                "Empty scene/HUD preview.");
            File.WriteAllBytes(Folder + "/approved-ui-" + size.x + "x" + size.y + ".png", frame.EncodeToPNG());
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

    private static JObject Status(params string[] kinds) => new JObject {
        ["effects"] = new JArray(kinds.Select(kind => new JObject {
            ["kind"] = kind, ["fromTurn"] = 8, ["untilTurn"] = 12
        }))
    };

    private static void Require(bool condition, string reason)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(reason);
    }
}
