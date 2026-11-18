using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Checks actual scene mappings and existing HUD bindings in an isolated preview scene.</summary>
[InitializeOnLoad]
public static class BomRendererReviewValidation
{
    private const string Request = "Temp/BomRendererReview.request";
    private const string Report = "Temp/BomRendererReview.json";
    private const string Sword = "Assets/GreatSword_Animset/Model/Weapon/GreatSword_01.FBX";
    private static int checks;

    static BomRendererReviewValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        File.Delete(Request);
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate Slot Mapping and Authored HUD")]
    public static void Validate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            File.WriteAllText(Report, new JObject {
                ["status"] = "SKIP", ["reason"] = "Exit Play Mode before preview-scene validation."
            }.ToString());
            return;
        }
        checks = 0;
        var report = new JObject();
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var game = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<GameManager>(true)).Single();
            var slots = ValidateSlots(game);
            ValidateHud(game, report);
            Directory.CreateDirectory("Docs/BomWeapons");
            File.WriteAllText("Docs/BomWeapons/slots.json", slots.ToString());
            report["status"] = "PASS";
            report["checks"] = checks;
            report["slots"] = slots;
            report["scope"] = "Actual preview-scene assets and HUD components. No Play mode or backend signals.";
            Debug.Log("[BOM REVIEW] PASS: slots 0-9 on both fighters, slot 7 source pack, " +
                "authored HUD and zero-HP guard.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["checks"] = checks;
            report["error"] = exception.GetBaseException().Message;
            Debug.LogError("[BOM REVIEW] " + exception.GetBaseException().Message);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Report, report.ToString());
        }
    }

    private static void Check(bool value, string message)
    {
        checks++;
        if (!value) throw new InvalidOperationException(message);
    }

    private static JArray ValidateSlots(GameManager game)
    {
        var result = new JArray();
        var select = typeof(GameManager).GetMethod("TrySelectBomMove", BindingFlags.Instance | BindingFlags.NonPublic);
        for (int slot = 0; slot < 10; slot++)
        {
            var command = new JObject {
                ["kind"] = "ATTACK", ["slot"] = slot, ["actionId"] = "offline-review-" + slot,
                ["deadline"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 60000,
                ["hitTimeline"] = new JArray(new JObject { ["hpLoss"] = 90000, ["blockLoss"] = 0 })
            };
            Check(BomWeaponProtocol.TryRead(command, true, out var pool, out _), "Invalid slot " + slot);
            var row = new JObject { ["slot"] = slot, ["weaponPool"] = pool.ToString() };
            foreach (var side in new[] { PlayerUI.Side.Left, PlayerUI.Side.Right })
            {
                var moves = game.BomMoves(side, pool).ToArray();
                Check(moves.Length > 0, "Empty pool at slot " + slot + " " + side);
                if (slot == 6)
                    Check(moves.All(move => move.weapon == TrumpWeaponManager.WeaponType.None),
                        "Slot 6 is not unarmed.");
                if (slot == 7)
                    Check(moves.All(move => AssetDatabase.GetAssetPath(move.sourcePair.attackerWeaponPrefab) == Sword),
                        "Slot 7 uses the wrong greatsword pack.");
                var args = new object[] { command, side, null, BomWeaponId.None, null };
                Check((bool)select.Invoke(game, args), "One-hit BE action rejected at slot " + slot + ": " + args[4]);
                var selected = (CombatTripletData)args[2];
                Check(moves.Contains(selected), "Selection escaped the intended pool.");
                row[side == PlayerUI.Side.Left ? "variantsA" : "variantsB"] =
                    new JArray(moves.Select(move => move.moveName));
            }
            result.Add(row);
        }
        return result;
    }

    private static void ValidateHud(GameManager game, JObject report)
    {
        var ui = game.uiManager;
        Check(ui && ui.left.hpSlider && ui.right.hpSlider, "Scene has missing original HP references.");
        var left = ui.left.hpSlider;
        var right = ui.right.hpSlider;
        var leftLayout = Layout(left);
        var rightLayout = Layout(right);
        var state = new BomBattleState();
        state.Reset("offline-review", 300000);
        state.A.Hp = 0;
        state.B.Hp = 65500;
        var hud = game.gameObject.AddComponent<BomArenaHud>();
        hud.Initialize(game, ui, state);
        Check(!hud.Root.GetComponent<Canvas>() && hud.Root.parent == left.GetComponentInParent<Canvas>(true).transform,
            "Information must reuse the authored HP Canvas even when the UI manager lives elsewhere.");
        Check(ui.left.hpSlider == left && ui.right.hpSlider == right, "Original HP sliders were replaced.");
        Check(left.gameObject.activeSelf && right.gameObject.activeSelf, "Original HP bars remain hidden.");
        Check(Layout(left) == leftLayout && Layout(right) == rightLayout, "Authored HP layout/style changed.");
        Check(left.value == 0 && Mathf.Abs(right.value - 65500f / 300000) < .0001f, "HP fill does not match state.");
        Check(ui.left.healthText.text == "0 / 3,000" && ui.right.healthText.text == "655 / 3,000",
            "Original HP text has wrong centi formatting.");
        Check(!ui.knockout.Pending && !ui.knockout.HasShown, "Zero HP incorrectly triggered local KO.");
        Check(hud.Root.GetComponentsInChildren<Slider>(true).Length == 0,
            "The resource layer must not add interactive/duplicate HP sliders.");
        Check(!ui.left.rageSlider.gameObject.activeSelf && !ui.right.rageSlider.gameObject.activeSelf,
            "Legacy rage widgets duplicate the new Ultimate bars.");
        if (hud.ApprovedView != null)
            Check(hud.ApprovedView.DesignRoot.GetComponentsInChildren<Image>().Count(image =>
                image.name == "Shield fill" || image.name == "Ultimate fill") == 4 &&
                !left.GetComponentInChildren<Graphic>().enabled,
                "Approved resources are missing or legacy HP graphics duplicate the new artwork.");
        else
            Check(hud.Root.GetComponentsInChildren<BomHudIcon>(true).Length == 4,
                "Expected a Shield and an Ultimate pictogram for each fighter.");
        report["hud"] = new JObject {
            ["leftHp"] = ui.left.healthText.text, ["rightHp"] = ui.right.healthText.text,
            ["resourceBars"] = 4, ["newSliders"] = 0, ["automaticKo"] = ui.knockout.Pending
        };
    }

    private static string Layout(Slider slider)
    {
        var rect = (RectTransform)slider.transform;
        var image = slider.fillRect ? slider.fillRect.GetComponent<Image>() : null;
        return rect.anchorMin + "/" + rect.anchorMax + "/" + rect.anchoredPosition + "/" + rect.sizeDelta +
            "/" + slider.direction + "/" + (image ? AssetDatabase.GetAssetPath(image.sprite) : "") +
            "/" + (image ? image.color.ToString() : "");
    }
}
