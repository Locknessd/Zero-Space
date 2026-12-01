using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Offline component/lifetime checks. No connection, scene save or Player build.</summary>
[InitializeOnLoad]
public static class BomCombatPerformanceValidation
{
    private const string Folder = "Logs/CombatPerformance-20261121";
    private const string Request = "Temp/BomCombatPerformance.request";
    private static int checks;

    static BomCombatPerformanceValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate Combat Performance Pools")]
    public static void Validate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        checks = 0;
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var game = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
            var state = new BomBattleState();
            state.Reset("offline-performance", 300000);
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            hud.Initialize(game, game.uiManager, state);
            CheckPopups(game, hud);
            CheckStatuses(game);
            report["poolChecks"] = checks;
            FrankRetarget.Editor.FrankRetargetBuilder.ValidateAlignedWeaponVfx();
            report["trailValidation"] = "PASS: contacts, blade alignment, 60 Hz, frame jumps, clock and lifetime";
            report["status"] = "PASS";
            report["vpsCombatFpsVerified"] = false;
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["checks"] = checks;
            report["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/validation.json", report.ToString());
            Debug.Log("[BOM Combat Performance] " + report.Value<string>("status") + "; " + Folder);
        }
    }

    private static void CheckPopups(GameManager game, BomArenaHud hud)
    {
        var effects = game.gameObject.AddComponent<BomSkillEffects>();
        effects.Initialize(game);
        var ids = hud.Root.GetComponentsInChildren<Text>(true)
            .Where(label => label.name == "Damage popup").Select(label => label.GetInstanceID()).OrderBy(id => id)
            .ToArray();
        Check(ids.Length == 12 && effects.PooledBadgeCount == 12, "Damage labels were not preallocated.");
        var layer = hud.Root.Find("Damage popup canvas") as RectTransform;
        Canvas.ForceUpdateCanvases();
        Check(layer && layer.GetComponent<Canvas>() && !layer.GetComponent<Canvas>().overrideSorting,
            "Damage popup canvas must inherit the authored sorting space.");
        Check((layer.rect.size - hud.Root.rect.size).sqrMagnitude < .01f &&
            layer.localScale == Vector3.one && layer.anchoredPosition.sqrMagnitude < .01f,
            "Nested damage canvas changed HUD coordinate space.");
        for (int match = 0; match < 5; match++)
        {
            for (int i = 0; i < 120; i++) effects.Show(i % 2 == 0 ? "A" : "B", "-" + i);
            Check(effects.ActiveBadgeCount == 12, "Concurrent damage cap changed.");
            var current = hud.Root.GetComponentsInChildren<Text>(true)
                .Where(label => label.name == "Damage popup").Select(label => label.GetInstanceID())
                .OrderBy(id => id).ToArray();
            Check(ids.SequenceEqual(current), "Damage labels were recreated while hitting.");
            effects.Clear();
            effects.Clear();
            Check(effects.ActiveBadgeCount == 0 && effects.PooledBadgeCount == 12, "Clear destroyed the pool.");
        }
        effects.Show("A", "-123");
        DestroyPreviewComponent(effects);
        Check(hud.Root.GetComponentsInChildren<Text>(true).All(label => label.name != "Damage popup"),
            "Destroy leaked pooled damage labels.");
    }

    private static void CheckStatuses(GameManager game)
    {
        var vfx = game.GetComponent<BomStatusVfx>();
        var catalog = Resources.Load<BomStatusVfxCatalog>("Bom/StatusVfxCatalog");
        Check(vfx && catalog && catalog.statuses.Length > 0, "Missing authored status VFX.");
        var pool = game.transform.Find("BOM status VFX pool");
        Check(pool, "Missing status pool.");
        var warmed = pool.GetComponentsInChildren<ParticleSystem>(true)
            .Select(particle => particle.GetInstanceID()).OrderBy(id => id).ToArray();
        foreach (string side in new[] { "A", "B" })
        {
            foreach (var entry in catalog.statuses) vfx.Sync(side, Status(entry.kind), 2, "");
            vfx.PlayHealing(side);
        }
        var initial = pool.GetComponentsInChildren<ParticleSystem>(true)
            .Select(particle => particle.GetInstanceID()).OrderBy(id => id).ToArray();
        Check(warmed.SequenceEqual(initial), "First use allocated new status particle systems.");
        for (int match = 0; match < 4; match++)
        {
            foreach (string side in new[] { "A", "B" })
            {
                for (int i = 0; i < catalog.statuses.Length; i++)
                {
                    var kinds = Enumerable.Range(0, 4)
                        .Select(offset => catalog.statuses[(i + offset) % catalog.statuses.Length].kind).ToArray();
                    vfx.Sync(side, Status(kinds), 2, "");
                    Check(vfx.ActiveStatusCount(side) == Math.Min(3, kinds.Distinct().Count()),
                        "Status VFX cap or selection changed.");
                }
                vfx.PlayHealing(side);
                vfx.Sync(side, Status(), 2, "KO");
                Check(vfx.ActiveStatusCount(side) == 0 && !vfx.HealingInstance(side).activeSelf,
                    "KO did not stop effects.");
            }
            vfx.Clear();
            var current = pool.GetComponentsInChildren<ParticleSystem>(true)
                .Select(particle => particle.GetInstanceID()).OrderBy(id => id).ToArray();
            Check(initial.SequenceEqual(current), "Status changes recreated particle systems.");
        }
        DestroyPreviewComponent(vfx);
        Check(!pool, "Destroy leaked cached status effects.");
    }

    private static void DestroyPreviewComponent(MonoBehaviour component)
    {
        // Edit-mode preview components have never received Awake. Unity does not
        // guarantee their Player lifecycle callbacks; exercise cleanup explicitly.
        component.GetType().GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic)
            ?.Invoke(component, null);
        Object.DestroyImmediate(component);
    }

    private static JObject Status(params string[] kinds) => new JObject {
        ["effects"] = new JArray(kinds.Select(kind => new JObject {
            ["kind"] = kind, ["fromTurn"] = 1, ["untilTurn"] = 5
        }))
    };

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }
}
