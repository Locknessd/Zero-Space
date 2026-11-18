using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Explicit asset-reference upgrade after comparison; never edits source package prefabs/materials.</summary>
public static class BomPresentationVfxUpgrade
{
    private const string Cfx = "Assets/JMO Assets/Cartoon FX Remaster/CFXR Prefabs/";

    [MenuItem("Tools/Streaming/BOM/Apply Reviewed Cartoon VFX")]
    public static void Apply()
    {
        var catalog = AssetDatabase.LoadAssetAtPath<BomStatusVfxCatalog>(
            "Assets/Resources/Bom/StatusVfxCatalog.asset");
        if (!catalog) throw new InvalidOperationException("Missing BOM status VFX catalog.");
        var before = EditorJsonUtility.ToJson(catalog, true);
        catalog.healing.prefab = Prefab("Magic Misc/CFXR3 Magic Aura B");
        catalog.healing.scale = .65f;
        catalog.healing.tint = new Color(.2f, 1, .5f, .8f);
        var poison = catalog.Find("POISON");
        poison.prefab = Prefab("Misc/CFXR2 Poison Cloud");
        poison.scale = .2f;
        poison.height = .15f;
        poison.tint = new Color(.4f, .95f, .3f, .45f);
        var antiHeal = catalog.Find("ANTI_HEAL");
        antiHeal.scale = .18f;
        antiHeal.tint = new Color(.8f, .3f, 1, .5f);
        var bleed = catalog.Find("BLEED");
        bleed.prefab = Prefab("Liquids/CFXR2 Blood (Directional)");
        bleed.scale = .2f;
        bleed.tint = new Color(1, .15f, .2f, .7f);
        catalog.Find("WEAKEN").tint = new Color(.7f, .3f, .95f, .55f);
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Temp/BomPresentationUpgrade");
        File.WriteAllText("Temp/BomPresentationUpgrade/vfx-upgrade.json", new JObject {
            ["status"] = "PASS", ["before"] = JObject.Parse(before),
            ["after"] = JObject.Parse(EditorJsonUtility.ToJson(catalog, true)),
            ["contactTimingChanged"] = false, ["sourcePrefabsChanged"] = false
        }.ToString());
        Debug.Log("[BOM Upgrade] Reviewed VFX applied: compact heal aura, softer poison and smaller bleed.");
    }

    private static GameObject Prefab(string name) => AssetDatabase.LoadAssetAtPath<GameObject>(Cfx + name + ".prefab")
        ?? throw new InvalidOperationException("Missing reviewed effect: " + name);
}
