using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Creates only the BOM catalog; source Cartoon FX prefabs and materials stay untouched.</summary>
[InitializeOnLoad]
public static class BomStatusVfxSetup
{
    private const string CatalogPath = "Assets/Resources/Bom/StatusVfxCatalog.asset";
    private const string Prefabs = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/";

    static BomStatusVfxSetup() => EditorApplication.delayCall += InstallIfMissing;

    private static void InstallIfMissing()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            EditorApplication.delayCall += InstallIfMissing;
            return;
        }
        if (!File.Exists(CatalogPath)) Install();
    }

    [MenuItem("Tools/Streaming/BOM/Install Cartoon Status VFX")]
    public static void Install()
    {
        if (AssetDatabase.LoadAssetAtPath<BomStatusVfxCatalog>(CatalogPath)) return;
        var catalog = ScriptableObject.CreateInstance<BomStatusVfxCatalog>();
        catalog.healing = Entry("HEAL", "Magic Misc/CFXR3 Magic Aura B", new Color(.2f, 1, .5f, .8f), .65f, 0);
        catalog.statuses = new[] {
            Entry("WEAKEN", "Misc/CFXR Smoke Source Spiral", new Color(.7f, .3f, .95f, .55f), .22f, .35f),
            Entry("VULNERABILITY", "Expressions/CFXR2 Expression Angry (Loop, Frowns)",
                new Color(1, .3f, .2f), .38f, 1.05f),
            Entry("ANTI_HEAL", "Eerie/Variants/CFXR2 Poison Cloud + Skulls (Purple)",
                new Color(.8f, .3f, 1, .5f), .18f, .3f),
            Entry("BURN", "Fire/CFXR Fire", new Color(1, .55f, .15f), .38f, .05f),
            Entry("POISON", "Misc/CFXR2 Poison Cloud", new Color(.4f, .95f, .3f, .45f), .2f, .15f),
            Entry("BLEED", "Liquids/CFXR2 Blood (Directional)", new Color(1, .15f, .2f, .7f), .2f, .5f),
            Entry("ARMOR_BREAK", "Expressions/CFXR2 Expression Angry (Loop, Alt)",
                new Color(1, .5f, .2f), .38f, .85f),
            Entry("ENERGY_DRAIN", "Electric/CFXR Electrified 1", new Color(.55f, .25f, 1), .25f, .45f),
            Entry("CRIT", "Expressions/CFXR2 Expression Sparkles (Loop)",
                new Color(1, .9f, .2f), .38f, .9f),
            Entry("BLIND", "Expressions/CFXR2 Expression Stun (Loop)",
                new Color(.65f, .55f, 1), .38f, 1.05f)
        };
        Directory.CreateDirectory(Path.GetDirectoryName(CatalogPath));
        AssetDatabase.CreateAsset(catalog, CatalogPath);
        AssetDatabase.SaveAssets();
        Debug.Log("[BOM VFX] Installed Cartoon FX catalog: 10 statuses + independent healing aura.");
    }

    private static BomStatusVfxCatalog.Entry Entry(string kind, string name, Color tint, float scale, float height)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefabs + name + ".prefab");
        if (!prefab) throw new InvalidOperationException("Missing Cartoon FX prefab: " + name);
        return new BomStatusVfxCatalog.Entry {
            kind = kind, prefab = prefab, tint = tint, scale = scale, height = height
        };
    }
}
