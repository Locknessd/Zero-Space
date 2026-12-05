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
        side.UltimateReady = ready || side.Threshold > 0 && side.Energy >= side.Threshold;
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
