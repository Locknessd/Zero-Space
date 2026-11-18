using UnityEngine;

public static class MemeBattleUIServer
{
    /// <summary>Updates the existing HUD in centi units. Only server DYING/MATCH_ENDED may trigger down/KO.</summary>
    public static void UpdateServerHealth(this MemeBattleUI ui, MemeBattleUI.Side side, long currentCenti,
        long maxCenti, bool changed = false, bool damaged = false)
    {
        if (!ui) return;
        var slot = side == MemeBattleUI.Side.Left ? ui.left : ui.right;
        if (slot == null) return;
        if (slot.hpSlider)
        {
            float target = maxCenti > 0 ? Mathf.Clamp01((float)currentCenti / maxCenti) : 0;
            slot.hpSlider.SetValueWithoutNotify(target);
            ui.hudFeedback?.Health(side, target);
        }
        if (slot.healthText)
        {
            slot.healthText.horizontalOverflow = HorizontalWrapMode.Overflow;
            slot.healthText.text = BomArenaHud.Hp(currentCenti) + " / " + BomArenaHud.Hp(maxCenti);
            if (changed) ui.textEffects?.Pop(slot.healthText, damaged);
        }
        else if (ui.verboseLogging)
            Debug.LogWarning("UIManager: healthText is not assigned for side " + side);
        // Do not call the legacy UpdateHealth/ObserveHealth path: zero HP is not a server KO event.
    }
}
