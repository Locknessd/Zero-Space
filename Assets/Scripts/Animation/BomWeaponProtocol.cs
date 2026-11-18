using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

// Wire IDs are independent of TrumpWeaponManager.WeaponType and legacy skill slots.
public enum BomWeaponId
{
    None = 0,
    HeavyAxe = 1,
    AssassinSword = 2,
    DualSwords = 3,
    FrankGreatsword = 4,
    Katana = 5,
    Spear = 6,
    SwordShield = 7,
    GunSword = 8,
    ExecutionGreatsword = 9
}

[Serializable]
public sealed class BomWeaponPool
{
    public BomWeaponId weaponId;
    public string[] animations;

    public BomWeaponPool(BomWeaponId id, params string[] names)
    {
        weaponId = id;
        animations = names;
    }
}

public static class BomWeaponProtocol
{
    // BE slots are authoritative when present. Slot 7 uses the separate GreatSword_Animset pack.
    private static readonly int[] BackendSlotWeapons = { 3, 1, 6, 8, 5, 2, 0, 9, 4, 7 };

    public static BomWeaponPool[] Defaults() => new[] {
        new BomWeaponPool(BomWeaponId.None, "Light_1", "Light_3", "Vol10_CmnAtemi", "Vol10_CmnAtemi2",
            "Vol10_CmnAtemi3", "Light_JPBOM", "Light_SIHO", "Light_GSWING",
            "SlapFace_Sequence1", "SlapFace_Sequence2"),
        new BomWeaponPool(BomWeaponId.HeavyAxe, "Heavy_2"),
        new BomWeaponPool(BomWeaponId.AssassinSword, "Heavy_Assassin"),
        new BomWeaponPool(BomWeaponId.DualSwords, "Heavy_8"),
        new BomWeaponPool(BomWeaponId.FrankGreatsword, "Heavy_6"),
        new BomWeaponPool(BomWeaponId.Katana, "Heavy_Katana", "Samurai_Execution01", "Samurai_Execution10"),
        new BomWeaponPool(BomWeaponId.Spear, "Heavy_7"),
        new BomWeaponPool(BomWeaponId.SwordShield, "Heavy_5"),
        new BomWeaponPool(BomWeaponId.GunSword, "combo_01", "combo_02", "combo_03"),
        new BomWeaponPool(BomWeaponId.ExecutionGreatsword, "Frank_GreatSword_Attack_Ambush",
            "Frank_GreatSword_Attack_Execution1", "Frank_GreatSword_Attack_Execution2",
            "Frank_GreatSword_Attack_Execution3")
    };

    public static bool TryRead(JObject action, bool allowLegacySlot, out BomWeaponId id, out string error)
    {
        id = BomWeaponId.None;
        error = "";
        JToken slotToken = action?["slot"];
        if (allowLegacySlot && slotToken != null && slotToken.Type != JTokenType.Null)
        {
            if (slotToken.Type == JTokenType.Integer && int.TryParse(slotToken.ToString(), out int slot) &&
                slot >= 0 && slot < BackendSlotWeapons.Length)
            {
                id = (BomWeaponId)BackendSlotWeapons[slot];
                return true;
            }
            error = "ATTACK slot must be an integer in [0,9].";
            return false;
        }
        JToken raw = action?["weaponId"] ?? action?["weapon_id"];
        if (raw != null && raw.Type != JTokenType.Null)
        {
            if ((raw.Type == JTokenType.Integer || raw.Type == JTokenType.String) &&
                int.TryParse(raw.ToString(), out int value) && value >= 0 && value <= 9)
            {
                id = (BomWeaponId)value;
                return true;
            }
            error = "weaponId must be an integer in [0,9].";
            return false;
        }
        error = "Missing ATTACK slot/weaponId, or backend slot mapping is disabled.";
        return false;
    }

    public static int Choose(IReadOnlyList<string> names, string previous, Random random)
    {
        if (names == null || names.Count == 0) return -1;
        var eligible = new List<int>();
        for (int i = 0; i < names.Count; i++)
            if (names.Count == 1 || names[i] != previous) eligible.Add(i);
        if (eligible.Count == 0) return 0;
        return eligible[random.Next(eligible.Count)];
    }
}
