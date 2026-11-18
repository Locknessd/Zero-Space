using System.IO;
using FlatKit;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>Own pipeline/renderer/template assets; the existing renderer and source materials stay intact.</summary>
[InitializeOnLoad]
public static class BomAnimeCartoonSetup
{
    private const string Folder = "Assets/Resources/Bom/";
    static BomAnimeCartoonSetup() => EditorApplication.delayCall += InstallIfMissing;

    private static void InstallIfMissing()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += InstallIfMissing;
            return;
        }
        if (!File.Exists(Folder + "AnimeCartoonPipeline.asset")) Install();
    }

    [MenuItem("Tools/Streaming/BOM/Install Anime Cartoon Renderer")]
    public static void Install()
    {
        if (File.Exists(Folder + "AnimeCartoonPipeline.asset")) return;
        var sourceRenderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(
            "Assets/Rendering/BattleURP/BattleRenderer.asset");
        var renderer = Object.Instantiate(sourceRenderer);
        renderer.name = "BOM Anime Cartoon Renderer";
        AssetDatabase.CreateAsset(renderer, Folder + "AnimeCartoonRenderer.asset");
        var outlines = ScriptableObject.CreateInstance<ObjectOutlineRendererFeature>();
        outlines.name = "BOM thin character outlines";
        outlines.autoReferenceMaterials = false;
        outlines.Create();
        AssetDatabase.AddObjectToAsset(outlines, renderer);
        renderer.rendererFeatures.Add(outlines);
        renderer.SetDirty();
        EditorUtility.SetDirty(renderer);
        var source = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(
            "Assets/Rendering/BattleURP/BattleHigh.asset");
        var pipeline = Object.Instantiate(source);
        pipeline.name = "BOM Anime Cartoon Pipeline";
        var serialized = new SerializedObject(pipeline);
        serialized.FindProperty("m_RendererDataList").GetArrayElementAtIndex(0).objectReferenceValue = renderer;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.CreateAsset(pipeline, Folder + "AnimeCartoonPipeline.asset");
        var material = new Material(Shader.Find("FlatKit/Stylized Surface")) { name = "BOM anime style template" };
        material.SetFloat("_CelPrimaryMode", 1);
        material.SetFloat("_SelfShadingSize", .38f);
        material.SetFloat("_ShadowEdgeSize", .055f);
        material.SetFloat("_Flatness", .97f);
        material.SetFloat("_OutlineEnabled", 1);
        material.SetFloat("_OutlineWidth", .65f);
        material.SetFloat("_OutlineSpace", 0);
        material.SetFloat("_RimEnabled", 1);
        material.SetFloat("_FlatRimSize", .08f);
        material.SetFloat("_FlatRimEdgeSmoothness", .14f);
        material.SetFloat("_FlatRimLightAlign", .65f);
        material.SetFloat("_UnityShadowMode", 1);
        material.SetFloat("_UnityShadowPower", .18f);
        material.SetFloat("_SpecularEnabled", 0);
        material.SetColor("_OutlineColor", new Color(.06f, .075f, .1f, 1));
        material.SetColor("_FlatRimColor", new Color(.22f, .3f, .38f, 1));
        material.EnableKeyword("_CELPRIMARYMODE_SINGLE");
        material.EnableKeyword("DR_OUTLINE_ON");
        material.EnableKeyword("DR_RIM_ON");
        material.EnableKeyword("_OUTLINESPACE_SCREEN");
        material.EnableKeyword("_UNITYSHADOWMODE_MULTIPLY");
        AssetDatabase.CreateAsset(material, Folder + "AnimeCharacterTemplate.mat");
        AssetDatabase.SaveAssets();
        Debug.Log("[BOM Toon] Installed owned pipeline, actual FlatKit outline pass and anime material template.");
    }
}
