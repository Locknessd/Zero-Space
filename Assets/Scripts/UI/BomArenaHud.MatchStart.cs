using UnityEngine;

public sealed partial class BomArenaHud
{
    private BomMatchStartBanner startBanner;

    private void InitializeStartBanner(BomApprovedHudSkin skin)
    {
        startBanner = BomMatchStartBanner.Create(this, approved?.DesignRoot ?? Root,
            skin && skin.font ? skin.font : font);
    }

    // UI only: never holds the combat queue, changes time scale or schedules BE signals.
    public void ObserveMatchStart(string matchId, bool animate)
    {
        SynchronizeCombatPresentation(matchId);
        startBanner?.ObserveMatch(matchId, animate);
    }
}
