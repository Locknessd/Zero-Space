using FrankRetarget;
using UnityEngine;

public sealed partial class BattleImpactFeedback
{
    private readonly BomFinishingMotion bomFinisher = new BomFinishingMotion();
    private int bomFinisherPlayback = -1;
    public bool BomFinisherActive => HasLivePlayback && bomFinisher.Active;
    public bool BomFinisherHolding => BomFinisherActive && bomFinisher.Holding;
    public float BomFinisherRate => BomFinisherActive ? bomFinisher.Rate : 1;
    public int BomFinisherCount { get; private set; }

    /// <summary>Called only at the final authored contact after the BE damage plan reaches zero HP.</summary>
    public bool BeginBomFinisher(FrankBattlePairPlayback playback, BomCombatPresentationSettings settings,
        float deadlineBudgetSeconds)
    {
        if (!isActiveAndEnabled || !playback || !playback.Playing || !settings || !settings.finishingMotion ||
            clockPlayback != playback || !HasLivePlayback || bomFinisherPlayback == playback.PlaybackId)
            return false;
        bomFinisherPlayback = playback.PlaybackId;
        if (!bomFinisher.Begin(settings.finishingFreezeSeconds, settings.finishingSlowSeconds,
            settings.finishingRecoverySeconds, settings.finishingSpeed, deadlineBudgetSeconds)) return false;
        BomFinisherCount++;
        return true;
    }

    private void ResetBomFinisher()
    {
        bomFinisher.Reset();
        bomFinisherPlayback = -1;
    }
}
