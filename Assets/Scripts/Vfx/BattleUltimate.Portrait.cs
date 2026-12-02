using System.Collections.Generic;
using UnityEngine;

public sealed partial class BattleUltimate
{
    readonly Dictionary<Material, Material> portraits = new();
    readonly Dictionary<SkinnedMeshRenderer, Material[]> originalSlots = new();
    readonly List<SkinnedMeshRenderer> skins = new();
    readonly List<Material> slots = new();
    readonly HashSet<Material> currentSources = new();
    readonly List<Material> retiredSources = new();
    static readonly int LightingId = Shader.PropertyToID("_PortraitLight");
    static readonly int KickerId = Shader.PropertyToID("_Kicker");
    static readonly int KickerColorId = Shader.PropertyToID("_KickerColor");

    void BindPortrait(Animator animator)
    {
        if (!portraitShader || !animator) return;
        animator.GetComponentsInChildren(false, skins);
        foreach (var skin in skins)
        {
            skin.GetSharedMaterials(slots);
            for (int i = 0; i < slots.Count; i++)
            {
                Material source = slots[i];
                if (!source || !source.shader || source.renderQueue > 2450) continue;
                bool flatKit = source.shader.name == "FlatKit/Stylized Surface";
                if (!flatKit && source.shader.name != "Battle/URP/Toon Surface") continue;
                if (source.HasProperty("_AlphaClip") && source.GetFloat("_AlphaClip") > .5f) continue;
                if (!originalSlots.ContainsKey(skin)) originalSlots.Add(skin, skin.sharedMaterials);
                if (!portraits.TryGetValue(source, out Material portrait))
                {
                    string tex = flatKit ? "_BaseMap" : "_MainTex";
                    portrait = new Material(portraitShader) { name = source.name + " / ultimate" };
                    portrait.SetTexture("_BaseMap", source.GetTexture(tex));
                    portrait.SetTextureScale("_BaseMap", source.GetTextureScale(tex));
                    portrait.SetTextureOffset("_BaseMap", source.GetTextureOffset(tex));
                    portrait.SetColor("_BaseColor", source.GetColor(flatKit ? "_BaseColor" : "_Color"));
                    if (source.HasProperty("_Cull")) portrait.SetFloat("_Cull", source.GetFloat("_Cull"));
                    portraits.Add(source, portrait);
                }
                currentSources.Add(source);
                slots[i] = portrait;
            }
            if (originalSlots.ContainsKey(skin)) skin.SetSharedMaterials(slots);
        }
    }

    void RetireUnusedPortraits()
    {
        retiredSources.Clear();
        foreach (var source in portraits.Keys)
            if (!currentSources.Contains(source)) retiredSources.Add(source);
        foreach (var source in retiredSources)
        {
            Destroy(portraits[source]);
            portraits.Remove(source);
        }
        currentSources.Clear();
        retiredSources.Clear();
    }

    void UpdatePortrait(float weight, float charge, float pulse)
    {
        if (originalSlots.Count == 0) return;
        if (released && weight <= 0)
        {
            RestorePortrait();
            return;
        }
        Vector3 source = Vector3.Lerp(hand.position, impact, pulse) + Vector3.forward * .27f;
        Vector4 kicker = new Vector4(source.x, source.y, source.z, charge * .48f + pulse * 2.2f);
        Vector4 key = new Vector4(-facing * .72f, .83f, .76f, weight);
        Color tint = score.tint.linear;
        foreach (var material in portraits.Values)
        {
            material.SetVector(LightingId, key);
            material.SetVector(KickerId, kicker);
            material.SetColor(KickerColorId, tint);
        }
    }

    void RestorePortrait()
    {
        foreach (var binding in originalSlots)
        {
            if (!binding.Key) continue;
            binding.Key.GetSharedMaterials(slots);
            bool restored = false;
            for (int i = 0; i < Mathf.Min(slots.Count, binding.Value.Length); i++)
            {
                var original = binding.Value[i];
                if (!original || !portraits.TryGetValue(original, out var ours) || slots[i] != ours) continue;
                slots[i] = original;
                restored = true;
            }
            if (restored) binding.Key.SetSharedMaterials(slots);
        }
        originalSlots.Clear();
    }

    void DisposePortrait()
    {
        RestorePortrait();
        foreach (var material in portraits.Values) Destroy(material);
        portraits.Clear();
    }
}
