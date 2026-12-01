using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Offline VFX asset/pool audit. Does not save scenes or connect to a room.</summary>
[InitializeOnLoad]
public static class BomVfxPipelineValidation
{
    private const string Folder = "Logs/VfxPipeline-20261121";
    private const string Request = "Temp/BomVfxPipeline.request";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static BomVfxPipelineValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Request);
        Validate();
    }

    [MenuItem("Tools/Streaming/BOM/Validate VFX Pipeline Diagnostics")]
    public static void Validate()
    {
        Directory.CreateDirectory(Folder);
        var result = new JObject { ["utc"] = DateTime.UtcNow.ToString("O"), ["vmValidation"] = "PENDING" };
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        try
        {
            var game = scene.GetRootGameObjects().SelectMany(root =>
                root.GetComponentsInChildren<GameManager>(true)).Single();
            CheckPool();
            result["inactivePoolAndReuse"] = "PASS";
            var assets = new HashSet<GameObject>();
            var vfx = game.battleVfx;
            foreach (var field in typeof(BattleVfxPlayer).GetFields(BindingFlags.Instance | BindingFlags.Public))
                if (field.FieldType == typeof(GameObject) && field.GetValue(vfx) is GameObject prefab) assets.Add(prefab);
            foreach (var variant in vfx.impactVariants)
            {
                assets.Add(variant.light);
                assets.Add(variant.heavy);
                assets.Add(variant.stab);
            }
            foreach (var variant in vfx.skillVariants)
            {
                assets.Add(variant.cast);
                assets.Add(variant.projectile);
                assets.Add(variant.impact);
            }
            foreach (var variant in vfx.bladeSlashVariants) assets.Add(variant.prefab);
            var status = Resources.Load<BomStatusVfxCatalog>("Bom/StatusVfxCatalog");
            foreach (var entry in status.statuses) assets.Add(entry.prefab);
            assets.Add(status.healing.prefab);
            var report = new JArray();
            foreach (var prefab in assets.Where(asset => asset).OrderBy(AssetDatabase.GetAssetPath))
                report.Add(Audit(prefab));
            File.WriteAllText(Folder + "/vfx-assets.json", report.ToString());
            result["vfxPrefabsAudited"] = report.Count;
            BomCombatPerformanceValidation.Validate();
            var combat = JObject.Parse(File.ReadAllText("Logs/CombatPerformance-20261121/validation.json"));
            if (combat.Value<string>("status") != "PASS") throw new Exception("Combat regression validation failed.");
            File.Copy("Logs/CombatPerformance-20261121/validation.json", Folder + "/combat-validation.json", true);
            result["combat"] = "PASS";
            result["status"] = "PASS";
        }
        catch (Exception exception)
        {
            result["status"] = "FAIL";
            result["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/vfx-validation.json", result.ToString());
            Debug.Log("[BOM VFX pipeline] " + result.Value<string>("status") + "; " + Folder);
        }
    }

    private static void CheckPool()
    {
        var previous = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        var testScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        try { CheckPoolInScene(testScene); }
        finally
        {
            EditorSceneManager.CloseScene(testScene, true);
            if (previous.IsValid()) UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
        }
    }

    private static void CheckPoolInScene(UnityEngine.SceneManagement.Scene scene)
    {
        var host = new GameObject("Offline VFX pool host");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, scene);
        var player = host.AddComponent<BattleVfxPlayer>();
        var staging = new GameObject("Offline prefab staging");
        staging.SetActive(false);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(staging, player.gameObject.scene);
        var prefab = new GameObject("Offline VFX pool probe");
        prefab.transform.SetParent(staging.transform, false);
        prefab.AddComponent<BomVfxPoolProbe>();
        var particles = prefab.AddComponent<ParticleSystem>();
        var main = particles.main;
        main.playOnAwake = true;
        main.stopAction = ParticleSystemStopAction.Destroy;
        BomVfxPoolProbe.EnabledCount = 0;
        try
        {
            var create = typeof(BattleVfxPlayer).GetMethod("CreateInactiveInstance", Private);
            var instance = create.Invoke(player, new object[] { prefab });
            var instanceType = instance.GetType();
            var root = (GameObject)instanceType.GetField("root").GetValue(instance);
            if (root.activeSelf || !root.transform.parent.gameObject.activeInHierarchy ||
                BomVfxPoolProbe.EnabledCount != 0)
                throw new Exception("Prefab OnEnable ran before pooling was configured.");
            var configured = root.GetComponent<ParticleSystem>().main;
            if (configured.playOnAwake || configured.stopAction != ParticleSystemStopAction.None)
                throw new Exception("Particle pool flags were not configured.");
            var instances = (IList)typeof(BattleVfxPlayer).GetField("instances", Private).GetValue(player);
            instances.Add(instance);
            var find = typeof(BattleVfxPlayer).GetMethod("FindAvailableInstance", Private);
            if (!ReferenceEquals(find.Invoke(player, new object[] { prefab }), instance))
                throw new Exception("Inactive VFX instance was not reused.");
            root.SetActive(true);
            if (BomVfxPoolProbe.EnabledCount != 1)
                throw new Exception("Configured VFX OnEnable count=" + BomVfxPoolProbe.EnabledCount);
            root.SetActive(false);
            if (!ReferenceEquals(find.Invoke(player, new object[] { prefab }), instance))
                throw new Exception("Released VFX instance was lost.");
        }
        finally { Object.DestroyImmediate(staging); }
    }

    private static JObject Audit(GameObject prefab)
    {
        var particles = new JArray();
        foreach (var system in prefab.GetComponentsInChildren<ParticleSystem>(true))
        {
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            particles.Add(new JObject {
                ["name"] = system.name, ["maximumParticles"] = system.main.maxParticles,
                ["loop"] = system.main.loop, ["culling"] = system.main.cullingMode.ToString(),
                ["renderMode"] = renderer ? renderer.renderMode.ToString() : "none",
                ["gpuInstancing"] = renderer && renderer.enableGPUInstancing,
                ["materials"] = new JArray(renderer ? renderer.sharedMaterials.Where(material => material)
                    .Select(material => new JObject {
                        ["path"] = AssetDatabase.GetAssetPath(material),
                        ["shader"] = material.shader ? material.shader.name : "missing",
                        ["renderQueue"] = material.renderQueue, ["passes"] = material.passCount,
                        ["instancingEnabled"] = material.enableInstancing
                    }) : Enumerable.Empty<JObject>())
            });
        }
        return new JObject { ["prefab"] = AssetDatabase.GetAssetPath(prefab), ["particles"] = particles,
            ["note"] = "Authored maxima/flags only; not measured overdraw, active particle count or draw calls." };
    }
}
