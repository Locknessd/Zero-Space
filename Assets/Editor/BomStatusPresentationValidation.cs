using System;
using System.IO;
using System.Linq;
using System.Reflection;
using CartoonFX;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Exercises real HUD/VFX instances in BattleScene without sending signals or saving the scene.</summary>
[InitializeOnLoad]
public static partial class BomStatusPresentationValidation
{
    private const string Folder = "Temp/BomSpreadsheetReview";
    private static int checks;
    static BomStatusPresentationValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Folder + "/validate.request") || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Folder + "/validate.request");
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate Spreadsheet HUD and Cartoon VFX")]
    public static void Validate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        checks = 0;
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            BomStatusVfxSetup.Install();
            var game = scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<GameManager>(true))
                .Single();
            var state = new BomBattleState();
            var alpha = BomParticleTint.Recolor(new ParticleSystem.MinMaxGradient(
                new Color(.2f, .3f, .4f, .15f), new Color(.4f, .5f, .6f, .6f)), Color.green);
            Check(Mathf.Abs(alpha.colorMin.a - .15f) < .001f && Mathf.Abs(alpha.colorMax.a - .6f) < .001f,
                "Particle tint lost the authored opacity range.");
            state.Reset("offline-spreadsheet", 300000);
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            hud.Initialize(game, game.uiManager, state);
            var vfx = game.GetComponent<BomStatusVfx>();
            var catalog = Resources.Load<BomStatusVfxCatalog>("Bom/StatusVfxCatalog");
            Check(catalog && catalog.statuses.Length == 10 && catalog.healing.prefab, "Catalog incomplete.");
            foreach (var entry in catalog.statuses.Concat(new[] { catalog.healing }))
            {
                Check(AssetDatabase.GetAssetPath(entry.prefab).Contains("Cartoon FX Remaster"),
                    "Effect is not sourced from the requested Cartoon FX package: " + entry.kind);
                vfx.Sync("A", Status(entry.kind), 2, "");
                if (entry.kind == "HEAL") vfx.PlayHealing("A");
                foreach (var renderer in game.GetComponentsInChildren<ParticleSystemRenderer>(true)
                    .Where(r => r.transform.IsChildOf(vfx.transform.Find("BOM status VFX pool"))))
                    // Particle renderers can expose an unused null trail-material slot.
                    foreach (var material in renderer.sharedMaterials.Where(m => m))
                        Check(material && material.shader && material.shader.isSupported,
                            "Unsupported particle material: " + entry.kind + "/" + renderer.name +
                            "/" + material.name + "/" + (material.shader ? material.shader.name : "missing"));
            }
            vfx.Clear();
            state.A.Block = 60000;
            state.A.Energy = 65;
            state.B.Energy = 100;
            state.A.Status = Status("WEAKEN", "BURN", "POISON", "BLIND");
            state.B.Status = Status("CRIT", "BLEED", "ANTI_HEAL");
            state.TurnNo = 2;
            hud.Refresh();
            Check(vfx.ActiveStatusCount("A") == 3 && vfx.ActiveStatusCount("B") == 3,
                "Status world VFX cap must be three per fighter.");
            Check(BomEffectPresentation.Active(state.A.Status, 2).Count() == 4,
                "VFX cap truncated authoritative status data.");
            var labels = hud.Root.GetComponentsInChildren<Text>().Select(text => text.text).ToArray();
            Check(labels.Contains("SHIELD 600") && labels.Contains("ULT 65/100  LV 1"),
                "Resource labels do not match server values.");
            var design = hud.ApprovedView?.DesignRoot;
            var shield = design ? design.Find("Approved fighter A/Shield bar/Shield crop") as RectTransform :
                hud.Root.Find("Fighter A resources/Shield bar/Shield fill") as RectTransform;
            var ultimate = design ? design.Find("Approved fighter A/Ultimate bar/Ultimate crop") as RectTransform :
                hud.Root.Find("Fighter A resources/Ultimate bar/Ultimate fill") as RectTransform;
            Check(shield && Mathf.Abs((design ? shield.rect.width / 260 : shield.anchorMax.x) -
                .2f) < .001f, "Shield visual ratio is incorrect.");
            Check(ultimate && Mathf.Abs((design ? ultimate.rect.width / 288 : ultimate.anchorMax.x) -
                .65f) < .001f, "Ultimate ratio is incorrect.");
            Check(design ? design.GetComponentsInChildren<Image>().Count(image =>
                image.name == "Supplied status icon" && image.sprite) == 7 :
                hud.Root.GetComponentsInChildren<BomHudIcon>().Length == 11,
                "All seven active statuses must keep HUD icons even when world VFX are capped.");
            foreach (var badge in hud.Root.GetComponentsInChildren<Image>().Where(i => i.name == "Status badge"))
            {
                var label = badge.GetComponentInChildren<Text>();
                Check(label.text.StartsWith("CRIT") ? label.color.g > label.color.r : label.color.r > label.color.g,
                    "Positive/negative status colour is incorrect.");
                Check(label.text.All(letter => letter < 128 || letter == '\u00b7'), "Non-English HUD text.");
            }
            var active = Pool(game).Where(e => e.gameObject.activeSelf).ToArray();
            hud.PlayHealing("A");
            var heal = vfx.HealingInstance("A");
            hud.PlayHealing("A");
            Check(heal && heal == vfx.HealingInstance("A"), "Repeated heal created a duplicate instance.");
            Check(vfx.ActiveStatusCount("A") == 3, "Healing reset other statuses.");
            Check(active.All(t => t && t.gameObject.activeSelf),
                "Healing disabled/replaced an active status.");
            for (int i = 0; i < 20; i++) hud.Refresh();
            Check(Pool(game).Length == 7, "Repeated state updates grew the VFX pool.");
            foreach (var controller in game.transform.Find("BOM status VFX pool")
                .GetComponentsInChildren<CFXR_Effect>(true))
                Check(controller.clearBehavior == CFXR_Effect.ClearBehavior.None &&
                    (controller.cameraShake == null || !controller.cameraShake.enabled), "Unsafe Cartoon FX lifecycle.");
            Capture(scene, game, hud, report);
            var effects = (Array)typeof(BomStatusVfx).GetField("fighters",
                BindingFlags.NonPublic | BindingFlags.Instance).GetValue(vfx);
            var first = effects.GetValue(0);
            var healOwner = (BomCartoonEffect)first.GetType().GetField("Heal").GetValue(first);
            typeof(BomCartoonEffect).GetField("stoppedAt", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(healOwner, float.NegativeInfinity);
            healOwner.Tick(Vector3.zero, 2, 0, null);
            Check(!heal.activeSelf && vfx.ActiveStatusCount("A") == 3,
                "Heal expiry interrupted other statuses or retained its own particles.");
            state.TurnNo = 10;
            hud.Refresh();
            Check(vfx.ActiveStatusCount("A") == 0 && vfx.ActiveStatusCount("B") == 0,
                "Expired server statuses kept world VFX.");
            vfx.Sync("A", Status("BURN", "POISON"), 2, "");
            vfx.Sync("A", Status("BURN", "POISON"), 2, "KO");
            Check(vfx.ActiveStatusCount("A") == 0 && !heal.activeSelf, "KO did not stop status/heal VFX.");
            state.Reset("next-match", 300000);
            hud.ClearEffects();
            hud.Refresh();
            Check(vfx.ActiveStatusCount("A") == 0 && vfx.ActiveStatusCount("B") == 0,
                "New match retained previous VFX.");
            Check(!game.uiManager.knockout.Pending, "Presentation changes triggered local KO.");
            report["status"] = "PASS";
            report["checks"] = checks;
            report["scope"] = "Isolated actual scene and Cartoon FX assets; no backend or VPS connection.";
            Debug.Log("[BOM Spreadsheet] PASS: " + checks + " HUD/VFX checks.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["checks"] = checks;
            report["error"] = exception.ToString();
            Debug.LogError("[BOM Spreadsheet] " + exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/validation.json", report.ToString());
        }
    }

    private static Transform[] Pool(GameManager game)
    {
        var pool = game.transform.Find("BOM status VFX pool");
        return pool.Cast<Transform>().Where(t => t.name.StartsWith("BOM Cartoon ")).ToArray();
    }

    private static JObject Status(params string[] kinds) => new JObject {
        ["effects"] = new JArray(kinds.Select(kind => new JObject {
            ["kind"] = kind, ["fromTurn"] = 1, ["untilTurn"] = 5
        }))
    };

    private static void Check(bool value, string reason)
    {
        checks++;
        if (!value) throw new InvalidOperationException(reason);
    }
}
