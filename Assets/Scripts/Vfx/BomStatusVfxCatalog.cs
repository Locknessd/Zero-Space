using System;
using UnityEngine;

/// <summary>References existing Cartoon FX assets so Unity includes their textures/materials in the Player.</summary>
[CreateAssetMenu(menuName = "BOM/Status VFX catalog")]
public sealed class BomStatusVfxCatalog : ScriptableObject
{
    [Serializable]
    public sealed class Entry
    {
        public string kind;
        public GameObject prefab;
        public Color tint = Color.white;
        [Min(.01f)] public float scale = .5f;
        [Range(0, 1.2f)] public float height;
    }


    [Tooltip("One independent, restartable aura per fighter.")]
    public Entry healing;
    [Tooltip("Only the three newest distinct active server statuses get world VFX. HUD keeps all statuses.")]
    public Entry[] statuses = Array.Empty<Entry>();
    [Min(.1f)] public float healSeconds = 1.6f;

    public Entry Find(string kind)
    {
        foreach (var entry in statuses) if (entry != null && entry.kind == kind) return entry;
        return null;
    }
}
