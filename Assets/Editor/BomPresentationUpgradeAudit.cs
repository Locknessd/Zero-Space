using System;
using System.IO;
using System.Linq;
using CartoonFX;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Read-only inventory and GPU comparisons in isolated preview scenes.</summary>
[InitializeOnLoad]
public static class BomPresentationUpgradeAudit
{
    private const string Folder = "Temp/BomPresentationUpgrade";
    private const string Cfx = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/";
    private static readonly string[] Candidates = {
        "Magic Misc/CFXR3 Magic Aura A", "Magic Misc/CFXR3 Magic Aura B",
        "Magic Misc/CFXR3 Magic Aura B (Runic)", "Magic Misc/CFXR3 Magic Fountain",
        "Misc/CFXR2 Power Aura (Loop)", "Misc/CFXR2 Power Aura Alt (Loop)",
        "Misc/CFXR2 Poison Cloud", "Eerie/CFXR2 Poison Cloud + Skulls",
        "Fire/CFXR Fire", "Fire/CFXR Flame Crisp", "Fire/CFXR3 Fire",
        "Liquids/CFXR2 Blood (Fountain)", "Liquids/CFXR2 Blood (Directional)",
        "Expressions/CFXR2 Expression Stun (Loop)"
    };

    static BomPresentationUpgradeAudit() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Folder + "/audit.request") || EditorApplication.isUpdating ||
            EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
        string command = File.ReadAllText(Folder + "/audit.request");
        File.Delete(Folder + "/audit.request");
        if (command == "apply-vfx") BomPresentationVfxUpgrade.Apply();
        else if (command == "motion") BomArenaMotionValidation.Validate();
        else if (command == "ui") BomApprovedHudValidation.Validate();
        else if (command == "quality") BomPresentationQualityValidation.Validate();
        else Audit();
    }

    [MenuItem("Tools/Streaming/BOM/Audit Presentation Upgrade")]
    public static void Audit()
    {
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var paths = AssetDatabase.GetAllAssetPaths();
            var effects = paths.Where(path => path.EndsWith(".prefab") &&
                (path.IndexOf("vfx", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 path.IndexOf("effect", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 path.IndexOf("Cartoon", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 path.IndexOf("Toon Collection", StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            File.WriteAllLines(Folder + "/effect-prefab-inventory.txt", effects);
            report["effectPrefabCandidates"] = effects.Length;
            var roots = scene.GetRootGameObjects();
            var game = roots.SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
            var fields = new UnityEditor.SerializedObject(game.battleVfx);
            var bindings = new JObject();
            foreach (string key in new[] { "lightHit", "heavyHit", "landingDust", "bladeSlash", "shieldImpact" })
                bindings[key] = AssetDatabase.GetAssetPath(fields.FindProperty(key).objectReferenceValue);
            report["contactBindings"] = bindings;
            report["characterMaterials"] = new JArray(new[] { game.leftCombat, game.rightCombat }
                .SelectMany(c => c.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                .SelectMany(r => r.sharedMaterials).Where(m => m).Distinct().Select(m => new JObject {
                    ["material"] = AssetDatabase.GetAssetPath(m), ["shader"] = m.shader.name
                }));
            report["positions"] = new JObject {
                ["left"] = game.leftCombat.Animator.transform.position.ToString("F4"),
                ["right"] = game.rightCombat.Animator.transform.position.ToString("F4")
            };
            report["quality"] = new JObject {
                ["renderPipeline"] = QualitySettings.renderPipeline ? QualitySettings.renderPipeline.name : "default",
                ["vSync"] = QualitySettings.vSyncCount, ["targetFps"] = Application.targetFrameRate
            };
            report["candidatePreviews"] = new JArray(Candidates.Select(Render));
            report["status"] = "PASS";
            Debug.Log("[BOM Upgrade Audit] Read-only VFX inventory and 14 GPU comparisons complete.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogError("[BOM Upgrade Audit] " + exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/audit.json", report.ToString());
        }
    }

    private static JObject Render(string name)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Cfx + name + ".prefab");
        if (!prefab) return new JObject { ["name"] = name, ["missing"] = true };
        var preview = new PreviewRenderUtility();
        GameObject root = null;
        Texture2D texture = null;
        try
        {
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 1.8f;
            preview.camera.transform.SetPositionAndRotation(new Vector3(0, 1.3f, -7), Quaternion.identity);
            preview.camera.backgroundColor = new Color(.025f, .035f, .055f);
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            root = Object.Instantiate(prefab);
            root.transform.localScale *= .4f;
            preview.AddSingleGO(root);
            foreach (var controller in root.GetComponentsInChildren<CFXR_Effect>(true))
            {
                controller.clearBehavior = CFXR_Effect.ClearBehavior.None;
                controller.animatedLights = Array.Empty<CFXR_Effect.AnimatedLight>();
                if (controller.cameraShake != null) controller.cameraShake.enabled = false;
            }
            foreach (var light in root.GetComponentsInChildren<Light>(true)) light.enabled = false;
            var systems = root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var system in systems)
            {
                var main = system.main;
                main.stopAction = ParticleSystemStopAction.None;
                main.maxParticles = Mathf.Min(128, main.maxParticles);
                main.startColor = BomParticleTint.Recolor(main.startColor,
                    name.Contains("Fire") || name.Contains("Flame") ? new Color(1, .65f, .2f) :
                    name.Contains("Blood") ? new Color(1, .2f, .3f) : new Color(.25f, 1, .55f));
            }
            root.GetComponent<ParticleSystem>()?.Simulate(.65f, true, true);
            preview.BeginStaticPreview(new Rect(0, 0, 420, 420));
            preview.Render(true);
            texture = preview.EndStaticPreview();
            string file = name.Substring(name.LastIndexOf('/') + 1).Replace(' ', '_') + ".png";
            File.WriteAllBytes(Folder + "/" + file, texture.EncodeToPNG());
            return new JObject { ["name"] = name, ["image"] = file, ["particleSystems"] = systems.Length };
        }
        finally
        {
            if (texture) Object.DestroyImmediate(texture);
            if (root) Object.DestroyImmediate(root);
            preview.Cleanup();
        }
    }
}
