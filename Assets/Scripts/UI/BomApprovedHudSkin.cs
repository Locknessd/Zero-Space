using System;
using UnityEngine;

[CreateAssetMenu(menuName = "BOM/Approved HUD skin")]
public sealed class BomApprovedHudSkin : ScriptableObject
{
    [Serializable]
    public sealed class Item
    {
        public string key;
        public Sprite sprite;
        public Vector2 logicalSize;
        public Rect textRect;
        public Rect fillRect;
    }

    public Item[] sprites = Array.Empty<Item>();
    public Shader factionFillShader;
    public int schemaVersion;
    public Font font;
    public float statusBottomInset = 128;
    public Rect avatar, nameplate, hp, shield, ultimate, rescues, condition, turn, notice;

    public Item ItemFor(string key)
    {
        foreach (var item in sprites) if (item.key == key) return item;
        return null;
    }

    public Sprite Get(string key)
    {
        return ItemFor(key)?.sprite;
    }

    public Sprite StatusIcon(string kind)
    {
        string key;
        switch (kind)
        {
            case "WEAKEN": key = "weakened"; break;
            case "VULNERABILITY": key = "vulnerable"; break;
            case "ANTI_HEAL": key = "healing_reduced"; break;
            case "BURN": key = "burning"; break;
            case "POISON": key = "poisoned"; break;
            case "BLEED": key = "bleeding"; break;
            case "ARMOR_BREAK": key = "armor_broken"; break;
            case "ARMOR_PIERCE": key = "armor_pierced"; break;
            case "SHIELD_BREAK": key = "shield_broken"; break;
            case "ENERGY_DRAIN": key = "energy_drained"; break;
            case "ENERGY_GAIN": key = "energy_gained"; break;
            case "BLIND": key = "blind"; break;
            case "CRIT": key = "crit_boost"; break;
            case "CRITICAL_HIT": key = "critical_hit"; break;
            case "HEAL": key = "healed"; break;
            case "BLOCK": key = "shield_gained"; break;
            case "REVIVED": key = "revived"; break;
            case "ULTIMATE READY": key = "ultimate_ready"; break;
            case "STUN": key = "stunned"; break;
            default: key = "miss"; break;
        }
        return Get(key) ?? Get(key + "_256");
    }
}
