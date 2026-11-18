using System.Collections.Generic;
using UnityEngine;

/// <summary>Non-destructive cel/outline styling for current and replacement character skins.</summary>
public sealed class BomAnimeCartoonStyle : MonoBehaviour
{
    private readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
    private readonly Dictionary<SkinnedMeshRenderer, Material[]> originals =
        new Dictionary<SkinnedMeshRenderer, Material[]>();
    private readonly List<BattleCharacterAppearance> appearances = new List<BattleCharacterAppearance>();
    private GameManager game;
    private Material template;
    public int StyledMaterialCount => copies.Count;

    public void Initialize(GameManager manager)
    {
        if (game) return;
        game = manager;
        template = Resources.Load<Material>("Bom/AnimeCharacterTemplate");
        if (!template)
        {
            Debug.LogWarning("[BOM Toon] Anime material template is missing; existing character materials retained.");
            return;
        }
        foreach (var fighter in new[] { game.leftCombat, game.rightCombat })
        {
            var appearance = fighter ? fighter.GetComponent<BattleCharacterAppearance>() : null;
            if (!appearance) continue;
            appearances.Add(appearance);
            appearance.Changed += Apply;
        }
        Apply();
    }

    private void Apply()
    {
        RestoreMaterials();
        foreach (var fighter in new[] { game.leftCombat, game.rightCombat })
        {
            if (!fighter || !fighter.Animator) continue;
            foreach (var renderer in fighter.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var materials = renderer.sharedMaterials;
                originals[renderer] = materials;
                var styled = new Material[materials.Length];
                for (int i = 0; i < materials.Length; i++) styled[i] = Style(materials[i]);
                renderer.sharedMaterials = styled;
            }
        }
        Debug.Log("[BOM Toon] Applied textured cel shading and thin outlines to " + copies.Count +
            " owned material copies; source assets unchanged.");
    }

    private Material Style(Material source)
    {
        if (!source) return null;
        if (copies.TryGetValue(source, out var existing)) return existing;
        var result = new Material(source) { name = "BOM anime " + source.name };
        var texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : source.mainTexture;
        var tint = source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") :
            source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
        var scale = source.HasProperty("_BaseMap") ? source.GetTextureScale("_BaseMap") : source.mainTextureScale;
        var offset = source.HasProperty("_BaseMap") ? source.GetTextureOffset("_BaseMap") : source.mainTextureOffset;
        if (result.shader != template.shader) result.shader = template.shader;
        result.SetTexture("_BaseMap", texture);
        result.SetTextureScale("_BaseMap", scale);
        result.SetTextureOffset("_BaseMap", offset);
        result.SetColor("_BaseColor", tint);
        result.SetColor("_ColorDim", new Color(tint.r * .65f, tint.g * .72f, tint.b * .8f, 1));
        foreach (string name in new[] { "_CelPrimaryMode", "_SelfShadingSize", "_ShadowEdgeSize", "_Flatness",
            "_OutlineEnabled", "_OutlineWidth", "_OutlineSpace", "_OutlineDepthOffset", "_CameraDistanceImpact",
            "_RimEnabled", "_FlatRimSize", "_FlatRimEdgeSmoothness", "_FlatRimLightAlign",
            "_UnityShadowMode", "_UnityShadowPower", "_UnityShadowSharpness", "_SpecularEnabled" })
            if (result.HasProperty(name)) result.SetFloat(name, template.GetFloat(name));
        result.SetColor("_OutlineColor", template.GetColor("_OutlineColor"));
        result.SetColor("_FlatRimColor", template.GetColor("_FlatRimColor"));
        result.DisableKeyword("_CELPRIMARYMODE_NONE");
        result.DisableKeyword("_CELPRIMARYMODE_STEPS");
        result.DisableKeyword("_CELPRIMARYMODE_CURVE");
        result.EnableKeyword("_CELPRIMARYMODE_SINGLE");
        result.EnableKeyword("DR_OUTLINE_ON");
        result.EnableKeyword("_OUTLINESPACE_SCREEN");
        result.DisableKeyword("_OUTLINESPACE_OBJECT");
        result.EnableKeyword("DR_RIM_ON");
        result.DisableKeyword("DR_SPECULAR_ON");
        result.EnableKeyword("_UNITYSHADOWMODE_MULTIPLY");
        result.enableInstancing = true;
        copies.Add(source, result);
        return result;
    }

    private void RestoreMaterials()
    {
        foreach (var pair in originals) if (pair.Key) pair.Key.sharedMaterials = pair.Value;
        originals.Clear();
        foreach (var material in copies.Values)
        {
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
        copies.Clear();
    }

    public void RestoreStyle()
    {
        foreach (var appearance in appearances) if (appearance) appearance.Changed -= Apply;
        appearances.Clear();
        RestoreMaterials();
        game = null;
    }

    private void OnDestroy() => RestoreStyle();
}
