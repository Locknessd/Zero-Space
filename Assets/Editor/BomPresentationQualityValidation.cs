using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FlatKit;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Real GPU previews and restoration checks. Does not claim VPS utilization or streaming FPS.</summary>
public static class BomPresentationQualityValidation
{
    private const string Folder = "Temp/BomPresentationUpgrade";
    private static int checks;

    [MenuItem("Tools/Streaming/BOM/Validate Presentation Quality and Toon")]
    public static void Validate()
    {
        Directory.CreateDirectory(Folder);
        checks = 0;
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        string previousProfile = Environment.GetEnvironmentVariable("BOM_RENDERER_QUALITY");
        var previousPipeline = QualitySettings.renderPipeline;
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        BomRendererQuality quality = null;
        BomAnimeCartoonStyle toon = null;
        try
        {
            Environment.SetEnvironmentVariable("BOM_RENDERER_QUALITY", "high");
            var game = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<GameManager>(true))
                .Single();
            Require(game.leftCombat.Initialize() && game.rightCombat.Initialize(), "Fighters did not initialize.");
            var camera = scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Camera>(true))
                .First(c => c.CompareTag("MainCamera"));
            camera.scene = scene;
            var renderers = new[] { game.leftCombat, game.rightCombat }.SelectMany(fighter =>
                fighter.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true)).ToArray();
            var original = renderers.ToDictionary(renderer => renderer, renderer => renderer.sharedMaterials);
            var state = new BomBattleState();
            state.Reset("presentation-quality-preview", 1000000);
            state.A.Hp = 760200;
            state.B.Hp = 714800;
            state.A.Block = 325000;
            state.A.Energy = 68;
            state.B.Energy = 41;
            state.TurnNo = 9;
            state.A.Status = Status("BURN", "POISON", "BLIND");
            state.B.Status = Status("BLEED", "ANTI_HEAL", "CRIT");
            var hud = game.gameObject.AddComponent<BomArenaHud>();
            hud.Initialize(game, game.uiManager, state);
            hud.SetNotice("");
            var canvas = hud.Root.GetComponentInParent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = camera;
            canvas.planeDistance = camera.nearClipPlane + 1;
            Render(camera, hud, new Vector2Int(1280, 720), "before-toon");
            quality = game.gameObject.AddComponent<BomRendererQuality>();
            quality.Initialize();
            var pipeline = QualitySettings.renderPipeline as UniversalRenderPipelineAsset;
            Require(pipeline && pipeline != previousPipeline, "Quality changed the shared asset.");
            Require(pipeline.renderScale == 1.15f && pipeline.msaaSampleCount == 4 &&
                pipeline.mainLightShadowmapResolution == 4096 && pipeline.shadowCascadeCount == 4,
                "High quality parameters are incorrect.");
            var rendererData = new SerializedObject(pipeline).FindProperty("m_RendererDataList")
                .GetArrayElementAtIndex(0).objectReferenceValue as UniversalRendererData;
            Require(rendererData && rendererData.rendererFeatures.Any(feature =>
                feature is ObjectOutlineRendererFeature && feature.isActive), "Actual outline render pass missing.");
            toon = game.gameObject.AddComponent<BomAnimeCartoonStyle>();
            toon.Initialize(game);
            Require(toon.StyledMaterialCount >= 2, "Character styling did not apply to both fighters.");
            foreach (var renderer in renderers)
            {
                for (int index = 0; index < original[renderer].Length; index++)
                {
                    var source = original[renderer][index];
                    var styled = renderer.sharedMaterials[index];
                    Require(styled != source && styled.shader.name == "FlatKit/Stylized Surface" &&
                        styled.IsKeywordEnabled("DR_OUTLINE_ON") && styled.IsKeywordEnabled("DR_RIM_ON"),
                        "Actual character shader/outline keywords were not applied.");
                    Require(styled.GetTexture("_BaseMap") == source.GetTexture("_BaseMap") &&
                        styled.GetTextureScale("_BaseMap") == source.GetTextureScale("_BaseMap") &&
                        styled.GetTextureOffset("_BaseMap") == source.GetTextureOffset("_BaseMap") &&
                        styled.GetColor("_BaseColor") == source.GetColor("_BaseColor"),
                        "Texture, UV or base tint changed.");
                }
            }
            var adjust = typeof(BomRendererQuality).GetMethod("AdjustScale", BindingFlags.Instance |
                BindingFlags.NonPublic);
            for (int i = 0; i < 30; i++) adjust.Invoke(quality, new object[] { 18.0 });
            Require(Mathf.Abs(quality.EffectiveRenderScale - 1) < .001f, "Adaptive minimum exceeded.");
            for (int i = 0; i < 30; i++) adjust.Invoke(quality, new object[] { 8.0 });
            Require(Mathf.Abs(quality.EffectiveRenderScale - 1.15f) < .001f, "Adaptive maximum exceeded.");
            adjust.Invoke(quality, new object[] { 0.0 });
            Require(Mathf.Abs(quality.EffectiveRenderScale - 1.15f) < .001f, "Unknown GPU timing changed quality.");
            foreach (var effect in game.GetComponentsInChildren<ParticleSystem>()) effect.Simulate(.65f, false, true);
            Render(camera, hud, new Vector2Int(1920, 1080), "final-presentation");
            Render(camera, hud, new Vector2Int(1280, 720), "final-presentation");
            toon.RestoreStyle();
            Object.DestroyImmediate(toon);
            foreach (var renderer in renderers)
                Require(renderer.sharedMaterials.SequenceEqual(original[renderer]), "Owned materials leaked.");
            quality.Restore();
            Require(QualitySettings.renderPipeline == previousPipeline, "Runtime pipeline did not restore.");
            report["status"] = "PASS";
            report["checks"] = checks;
            report["localPreviewGpu"] = SystemInfo.graphicsDeviceName;
            report["adaptiveCheck"] = "Injected GPU timings validate bounds/hysteresis; not measured VPS timings.";
            report["vpsGpuUtilization"] = "NOT MEASURED";
            Debug.Log("[BOM Presentation] PASS: " + checks + " pipeline/material/restore/GPU-preview checks.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogError("[BOM Presentation] " + exception);
        }
        finally
        {
            if (toon)
            {
                toon.RestoreStyle();
                Object.DestroyImmediate(toon);
            }
            if (quality) quality.Restore();
            Environment.SetEnvironmentVariable("BOM_RENDERER_QUALITY", previousProfile);
            EditorSceneManager.ClosePreviewScene(scene);
            File.WriteAllText(Folder + "/quality-validation.json", report.ToString());
        }
    }

    private static void Render(Camera camera, BomArenaHud hud, Vector2Int size, string name)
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
            Require(frame.GetPixels32().Count(p => p.g > 60) > size.x * size.y / 10, "GPU preview is empty.");
            File.WriteAllBytes(Folder + "/" + name + "-" + size.x + "x" + size.y + ".png", frame.EncodeToPNG());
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
