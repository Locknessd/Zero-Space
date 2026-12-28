using FrankRetarget;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class GameManager
{
    private FrankBattlePairPlayback _bomResultFinisher;
    private string _bomResultWinner, _bomResultLoser;

    private void PresentBomFinishingMotion(JObject action, FrankBattlePairPlayback playback,
        CombatTripletData move, long beforeHp, long afterHp, int contact, int contactCount)
    {
        if (beforeHp <= 0 || afterHp > 0 || contact != contactCount || !playback || !_bomHud) return;
        var feedback = GetComponent<BattleImpactFeedback>();
        if (!feedback || !action.Value<long?>("deadline").HasValue) return;
        // Existing heavy presentation never runs below .24. Reserve that conservative motion tail,
        // the normal recovery and extra time for landing holds/signals before granting a cosmetic window.
        float motionLeft = Mathf.Max(0, playback.Duration - playback.SampleTime);
        float recovery = Mathf.Max(0, BomAnimationTimeline.EstimatedTotal(move) - playback.Duration);
        double left = (action.Value<long>("deadline") - (double)_bom.ServerNow) / 1000;
        double reserve = motionLeft / .24f + recovery + Mathf.Max(1, bomActionSafetySeconds);
        float budget = (float)System.Math.Max(0, System.Math.Min(3, left - reserve));
        bool started = feedback.BeginBomFinisher(playback, _bomHud.CombatSettings, budget);
        if (Application.isPlaying)
            Debug.Log("[BOM Finisher] contact=" + contact + " motion=" + (started ? "hold-then-slow" : "skipped") +
                " budgetSeconds=" + budget.ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
        // Zero HP authorizes only visual impact. KO text/winner still require MATCH_ENDED reason=KO.
    }

    private bool HasBomFinishingMotion()
    {
        var feedback = GetComponent<BattleImpactFeedback>();
        return feedback && feedback.BomFinisherActive;
    }

    private bool KeepBomKoFollowThrough(JObject result)
    {
        if (!BomCombatPresentationGate.IsKnockout(result) || !HasBomFinishingMotion()) return false;
        string winner = result.Value<string>("winner");
        if (_bomAction?.Value<string>("actor") != winner) return false;
        var playback = CombatFor(BomSide(winner))?.SourcePlayback;
        if (!playback || !playback.Playing) return false;
        _bomResultFinisher = playback;
        _bomResultWinner = winner;
        _bomResultLoser = winner == "A" ? "B" : "A";
        return true;
    }

    private void AdvanceBomKoFollowThrough()
    {
        if (string.IsNullOrEmpty(_bomResultWinner) || _bomResultFinisher && _bomResultFinisher.Playing &&
            _bomAction != null && _bom.ServerNow < (_bomAction.Value<long?>("deadline") ?? 0)) return;
        string winner = _bomResultWinner, loser = _bomResultLoser;
        StopBomAction();
        CombatFor(BomSide(loser))?.HoldServerDownPose();
        CombatFor(BomSide(winner))?.PlayVictory();
    }

    private void ClearBomKoFollowThrough()
    {
        _bomResultFinisher = null;
        _bomResultWinner = _bomResultLoser = null;
    }
}
