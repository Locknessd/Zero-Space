using System;
using Newtonsoft.Json.Linq;

public sealed partial class BomBattleState
{
    public void SetUltimate(string name, JToken data, bool ready = false)
    {
        var side = Side(name);
        if (side == null || data == null) return;
        side.Energy = Math.Max(0, data.Value<long?>("energy") ?? side.Energy);
        side.Threshold = Math.Max(0, data.Value<long?>("threshold") ?? side.Threshold);
        side.Charges = ReadChargeValue(data["charges"], side.Charges);
        side.ChargeDamage = ReadChargeValue(data["chargeDamage"], side.ChargeDamage);
        side.UltimateReady = ready || side.Threshold > 0 && side.Energy >= side.Threshold;
    }

    public void SkillCharges(JObject payload)
    {
        if (!IsRage || payload == null) return;
        var side = Side(payload.Value<string>("side"));
        if (side == null) return;
        side.Charges = ReadChargeValue(payload["pending"], side.Charges);
        side.ChargeDamage = ReadChargeValue(payload["damage"], side.ChargeDamage);
        // This is authoritative presentation metadata. Only ACTION_STARTED starts an animation.
    }

    private static long ReadChargeValue(JToken value, long fallback)
    {
        return value != null && (value.Type == JTokenType.Integer || value.Type == JTokenType.String) &&
            long.TryParse(value.ToString(), out long parsed) ? Math.Max(0, parsed) : fallback;
    }

    public void SkillUsed(JObject payload)
    {
        if (!IsRage || payload?.Value<string>("kind") != "ATTACK") return;
        SetUltimate(payload.Value<string>("side"), payload);
    }

    public void ActionStarted(JObject payload)
    {
        if (!IsRage || payload?.Value<string>("kind") != "ULTIMATE") return;
        var side = Side(payload.Value<string>("actor"));
        if (side == null) return;
        side.Energy = 0;
        side.UltimateReady = false;
    }

    public static bool IsOrdinaryAttack(JObject action)
    {
        return action?.Value<string>("kind") == "ATTACK" &&
            (action["slot"] == null || action["slot"].Type == JTokenType.Null) &&
            (action["weaponId"] == null || action["weaponId"].Type == JTokenType.Null) &&
            (action["weapon_id"] == null || action["weapon_id"].Type == JTokenType.Null);
    }

    public bool TryReadAttack(JObject action, bool allowLegacySlot, out bool ordinary,
        out BomWeaponId weapon, out string error)
    {
        ordinary = IsOrdinaryAttack(action);
        weapon = BomWeaponId.None;
        error = "";
        if (action?.Value<string>("kind") != "ATTACK") { error = "Unknown action kind."; return false; }
        if (ordinary) return true;
        // RAGE charge releases use the same authoritative slot table as SLOTS.
        return BomWeaponProtocol.TryRead(action, IsRage || allowLegacySlot, out weapon, out error);
    }

    public int RequiredContactCount(JObject action)
    {
        if (IsOrdinaryAttack(action)) return 1;
        return IsRage && action?.Value<string>("kind") == "ATTACK"
            ? (action["hitTimeline"] as JArray)?.Count ?? 0 : 0;
    }

    public static bool UsesSkillPresentation(bool rage, JObject action) => !rage || !IsOrdinaryAttack(action);

    public static bool ShouldSendNearEnd(JObject action, bool alreadyObserved) =>
        !alreadyObserved && action?.Value<bool?>("finalOfTurn") == true;

    public static bool HoldBetweenActions(JObject action)
    {
        return action?.Value<bool?>("finalOfTurn") == false;
    }

    public static bool RetiredRageEvent(string name)
    {
        return name == "BLOCK_ADDED" || name == "EFFECT_APPLIED" || name == "EFFECT_TICK" ||
            name == "ENERGY_DRAINED" || name == "AUTO_HIT_ADDED" || name == "SLOT_LOCKED";
    }
}
