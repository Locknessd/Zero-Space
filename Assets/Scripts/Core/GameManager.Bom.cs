using System;
using System.Collections;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class GameManager
{
    private readonly BomBattleState _bom = new BomBattleState();
    private BomArenaHud _bomHud;
    private BomSkillEffects _bomEffects;
    private BomWeaponVfx _bomWeaponVfx;
    private Coroutine _bomActionRoutine;
    private JObject _bomAction;
    private string _bomLastFinished;
    private float _bomNextStartupDiagnostic;
    private readonly Vector3[] _bomHomePosition = new Vector3[2];
    private readonly Quaternion[] _bomHomeRotation = new Quaternion[2];
    public bool BomUsesRageRules => _bom.IsRage;

    private void InitializeBomRenderer()
    {
        if (!BomRendererSettings.Enabled) return;
        enableLocalInputTesting = false;
        debugMode = false;
        initialMatchId = "";
        _bom.Reset(null, 0, "RAGE");
        var quality = GetComponent<BomRendererQuality>();
        if (!quality) quality = gameObject.AddComponent<BomRendererQuality>();
        quality.Initialize();
        var toon = GetComponent<BomAnimeCartoonStyle>();
        if (!toon) toon = gameObject.AddComponent<BomAnimeCartoonStyle>();
        toon.Initialize(this);
        for (int i = 0; i < 2; i++)
        {
            var root = (i == 0 ? leftCombat : rightCombat).Animator.transform;
            _bomHomePosition[i] = root.position;
            _bomHomeRotation[i] = root.rotation;
        }
        _bomHud = gameObject.AddComponent<BomArenaHud>();
        _bomHud.Initialize(this, UI, _bom);
        _bomEffects = gameObject.AddComponent<BomSkillEffects>();
        _bomEffects.Initialize(this);
        _bomWeaponVfx = gameObject.AddComponent<BomWeaponVfx>();
        Debug.Log("[BOM] V4 renderer ready in " + gameObject.scene.path + "; awaiting snapshot/events.");
    }

    private void HandleBomMessage(string json)
    {
        var message = JObject.Parse(json);
        string type = message.Value<string>("type");
        if (type == "meme_battle_snapshot")
        {
            var snapshot = message["snapshot"] as JObject;
            bool holding = leftCombat && leftCombat.SourcePlayback && leftCombat.SourcePlayback.IsTerminalPoseHeld;
            if (_bomActionRoutine != null && (_bomLastFinished != _bomAction?.Value<string>("actionId") || holding) &&
                BomRendererSession.SameAction(_bom.MatchId,
                _bomAction?.Value<string>("actionId"), snapshot?.Value<string>("matchId"),
                (snapshot?["action"] as JObject)?.Value<string>("actionId")))
            {
                // Promotion checkpoint: retain the live timeline and already-consumed milestones.
                _bom.ContinuingSnapshot(snapshot);
                _bomHud?.SynchronizeCombatPresentation(_bom.MatchId);
                RefreshBomDownPoses();
                _bomHud?.Refresh();
                return;
            }
            bool preserveDown = snapshot?.Value<string>("matchId") == _bom.MatchId &&
                (snapshot?.Value<string>("status") == "ENDED" || snapshot?["dying"] is JObject);
            StopBomAction();
            _bomEffects?.Clear();
            ResetCombatQueue();
            ResetBomStage(preserveDown);
            if (snapshot == null)
            {
                _bomHud?.ObserveMatchStart(null, false);
                _bom.Reset(null, 0, "RAGE");
                Duel?.ServerBoundary(_bom, false);
                _matchEnded = false;
                _bomLastFinished = null;
                _bomHud?.SetNotice("WAITING FOR THE NEXT BATTLE");
                _bomHud?.Refresh();
                return;
            }
            _bom.Snapshot(snapshot);
            Duel?.ServerBoundary(_bom, false);
            Debug.Log("[BOM] Applied snapshot match=" + _bom.MatchId +
                " status=" + snapshot.Value<string>("status") +
                " turn=" + _bom.TurnNo + ". Snapshot history is not replayed.");
            _bomLastFinished = null;
            _matchEnded = snapshot.Value<string>("status") == "ENDED";
            _bomHud?.SetNotice(_matchEnded ? "BATTLE ENDED" : "");
            _bomHud?.ObserveMatchStart(_bom.MatchId, !_matchEnded && _bom.TurnNo == 0 &&
                !(snapshot["action"] is JObject) && !(snapshot["dying"] is JObject));
            if (snapshot["dying"] is JObject dying) BomDying(dying);
            if (snapshot["action"] is JObject action)
            {
                // Contract §4.3: checkpoint/fast-forward, never replay historical attacks.
                _bomLastFinished = action.Value<string>("actionId");
                Debug.Log("[BOM] Fast-forward snapshot action=" + _bomLastFinished + "; no historical animation replay.");
                SendBomSignal("meme_battle_animation_ended", action, (action["hitTimeline"] as JArray)?.Count ?? 0);
            }
            if (_matchEnded)
            {
                Debug.Log("[BOM] This match has already ENDED; waiting for a new MATCH_CREATED from BE.");
                BomMatchEnded(snapshot, false);
            }
        }
        else if (type == "meme_battle_state")
        {
            if (message["snapshot"] is JObject state) _bom.ApplyState(state);
        }
        else if (type == "meme_battle_event" && message["event"] is JObject envelope)
        {
            string eventType = envelope.Value<string>("eventType");
            var payload = envelope["payload"] as JObject;
            if (payload == null) return;
            if (eventType == "MATCH_CREATED")
            {
                StopBomAction();
                _bomEffects?.Clear();
                ResetCombatQueue();
                ResetBomStage();
                _matchEnded = false;
                _bomLastFinished = null;
                long maxHp = payload.Value<long?>("maxHp") ??
                    (payload["hp"]?.Type == JTokenType.Integer ? payload.Value<long>("hp") : 0);
                _bom.Reset(envelope.Value<string>("matchId"), maxHp, payload.Value<string>("rules"));
                Duel?.ServerBoundary(_bom, true);
                _bomHud?.SetNotice("");
                _bomHud?.ObserveMatchStart(_bom.MatchId, true);
            }
            else if (envelope.Value<string>("matchId") == _bom.MatchId) ApplyBomEvent(eventType, payload);
        }
        RefreshBomDownPoses();
        _bomHud?.Refresh();
    }

    private void RefreshBomDownPoses()
    {
        if (_bom.MaxHp <= 0) return;
        foreach (string side in new[] { "A", "B" })
        {
            var fighter = CombatFor(BomSide(side));
            if (!fighter) continue;
            if (_bom.Display(side).hp > 0) fighter.ReleaseUnconfirmedServerDownPose();
            else if (!fighter.IsBusy && !fighter.IsServerDownPoseHeld) fighter.HoldSourceDownPose();
        }
    }

    private void ApplyBomEvent(string eventType, JObject p)
    {
        if (_bom.IsRage && BomBattleState.RetiredRageEvent(eventType)) return;
        string side = p.Value<string>("side");
        switch (eventType)
        {
            case "ACTION_STARTED":
                if (_matchEnded)
                {
                    Debug.LogWarning("[BOM] Ignored ACTION_STARTED because the current match is ENDED.");
                    return;
                }
                if (p.Value<string>("actionId") == _bomAction?.Value<string>("actionId") ||
                    p.Value<string>("actionId") == _bomLastFinished) return;
                Debug.Log("[BOM] Apply ACTION_STARTED action=" + p.Value<string>("actionId") +
                    " actor=" + p.Value<string>("actor") + " target=" + p.Value<string>("target") +
                    " slot=" + p["slot"]);
                StopBomAction();
                _bom.ActionStarted(p);
                _bomAction = p;
                _bomActionRoutine = StartCoroutine(PlayBomAction(p));
                break;
            case "PRESENTATION_DELTA":
                _bom.ConfirmHit(p);
                break;
            case "ACTION_ENDED":
                if (_bomAction?.Value<string>("actionId") == p.Value<string>("actionId") &&
                    !(p.Value<string>("reason") == "ANIMATION_ENDED" && _bomResultFinisher) &&
                    !(p.Value<string>("reason") == "ANIMATION_ENDED" &&
                    _bomLastFinished == p.Value<string>("actionId") && BomBattleState.HoldBetweenActions(_bomAction)))
                    StopBomAction();
                break;
            case "SKILL_USED":
                _bom.SkillUsed(p);
                break;
            case "SKILL_CHARGES":
                _bom.SkillCharges(p);
                break;
            case "BLOCK_ADDED":
            case "HEAL_APPLIED":
            case "EFFECT_APPLIED":
            case "EFFECT_TICK":
                _bom.SetBars(side, p);
                _bomEffects?.Show(side, p.Value<string>("effect") ??
                    (eventType == "BLOCK_ADDED" ? "BLOCK" : "HEAL"), eventType == "HEAL_APPLIED");
                break;
            case "ENERGY_DRAINED":
                foreach (string name in new[] { "A", "B" })
                    if (p["energy"]?.Value<long?>(name) is long energy) _bom.Side(name).Energy = energy;
                _bomEffects?.Show(p.Value<string>("from"), "ENERGY_DRAIN");
                _bomEffects?.Show(p.Value<string>("to"), "ENERGY_GAIN");
                break;
            case "TURN_STARTED":
                _bom.TurnNo = p.Value<int?>("turnNo") ?? _bom.TurnNo;
                break;
            case "ULTIMATE_READY":
                _bom.SetUltimate(side, p, true);
                _bomEffects?.Show(side, "ULTIMATE READY");
                break;
            case "ULTIMATE_LEVEL_UP":
                if (_bom.Side(side) != null) _bom.Side(side).Level = p.Value<int>("level");
                break;
            case "TURN_SKIPPED":
                if (_bom.Side(side) != null && p["status"] is JObject status) _bom.Side(side).Status = status;
                _bomEffects?.Show(side, "STUN");
                break;
            case "DYING_STARTED":
                BomDying(p);
                break;
            case "REVIVED":
                if (_bom.Side(side) == null) break;
                CombatFor(BomSide(side))?.ClearServerDownPose();
                CombatFor(BomSide(side))?.ResetCombat();
                _bom.SetBars(side, p, "hp");
                _bom.Side(side).Status = new JObject();
                _bom.Side(side).Condition = "";
                _bomEffects?.Show(side, "REVIVED");
                break;
            case "MATCH_ENDED":
                // A terminal server event never waits for this visual tail. Keep the already-playing
                // finishing pose only; do not rewind contacts or block processing the next match.
                if (!KeepBomKoFollowThrough(p)) StopBomAction();
                BomMatchEnded(p);
                break;
            // Unknown, purchase, turn and slot events are intentionally cosmetic/no-ops.
        }
    }

    private static PlayerUI.Side BomSide(string side) => side == "A" ? PlayerUI.Side.Left : PlayerUI.Side.Right;

    private void ResetBomStage(bool preserveDown = false)
    {
        _bomWeaponVfx?.Clear();
        for (int i = 0; i < 2; i++)
        {
            var fighter = i == 0 ? leftCombat : rightCombat;
            if (fighter && !preserveDown) fighter.ClearServerDownPose();
            if (fighter && fighter.Animator)
                fighter.Animator.transform.SetPositionAndRotation(_bomHomePosition[i], _bomHomeRotation[i]);
        }
        positioningController?.FinishExchange(leftCombat, rightCombat);
    }

    private void BomDying(JObject dying)
    {
        string side = dying.Value<string>("side");
        if (_bom.Side(side) == null) return;
        bool finishing = HasBomFinishingMotion();
        if (!finishing) StopBomAction();
        _bom.Side(side).Condition = "DYING";
        _bom.Side(side).Rescues = dying.Value<int?>("rescuesLeft") ?? _bom.Side(side).Rescues;
        _bom.DyingDeadline = dying.Value<long?>("deadline") ?? 0;
        if (!finishing) CombatFor(BomSide(side))?.HoldServerDownPose();
    }

    private void BomMatchEnded(JObject p, bool animate = true)
    {
        _matchEnded = true;
        _bom.CompleteMatch(p);
        string winner = p.Value<string>("winner");
        if (winner == "A" || winner == "B")
        {
            Duel?.ServerState(_bom);
            Duel?.Finish(winner == "A" ? 0 : 1);
        }
        bool ko = (p.Value<string>("reason") ?? p.Value<string>("endReason")) == "KO";
        _bomHud?.PresentMatchResult(_bom.MatchId, p, animate);
        if (!ko || winner != "A" && winner != "B") return;
        string loser = winner == "A" ? "B" : "A";
        _bom.Side(loser).Condition = "KO";
        if (_bomResultFinisher && _bomResultFinisher.Playing) return;
        CombatFor(BomSide(loser))?.HoldServerDownPose();
        CombatFor(BomSide(winner))?.PlayVictory();
        if (!_bomHud && animate) UI?.knockout?.Present(ToUISide(BomSide(loser)), "Fighter " + loser);
    }

    private void SendBomSignal(string name, JObject action, int index = 0)
    {
        _socket?.SendRendererSignal(name, _bom.MatchId, action.Value<string>("actionId"), index);
    }

    private void StopBomAction()
    {
        ClearBomKoFollowThrough();
        _bom.EndDistributedAction(_bomAction?.Value<string>("actionId"));
        if (_bomWeaponVfx) _bomWeaponVfx.StopAction();
        if (_bomActionRoutine != null && this) StopCoroutine(_bomActionRoutine);
        _bomActionRoutine = null;
        _bomAction = null;
        if (leftCombat) leftCombat.ResetCombatKeepingServerDownPose();
        if (rightCombat) rightCombat.ResetCombatKeepingServerDownPose();
        if (MortalKombatCamera.Instance) MortalKombatCamera.Instance.EndAttackFocus();
    }

    private void TraceBomStartup()
    {
        bool ready = IsReadyForBattleEvents && (_loadingScene == null || _loadingScene.IsBattlePresentationReady) &&
            QueueError == null && _socket != null && Time.timeScale > 0;
        if (ready || _bomNextStartupDiagnostic == 0)
        {
            _bomNextStartupDiagnostic = Time.unscaledTime + 3;
            return;
        }
        if (Time.unscaledTime < _bomNextStartupDiagnostic) return;
        _bomNextStartupDiagnostic = Time.unscaledTime + 10;
        Debug.LogWarning("[BOM] Presentation waiting: ready=" + IsReadyForBattleEvents +
            " loadingReady=" + (_loadingScene == null || _loadingScene.IsBattlePresentationReady) +
            " socketBound=" + (_socket != null) + " pending=" + (_socket?.PendingBattleMessageCount ?? 0) +
            " faulted=" + (QueueError != null) + " timeScale=" + Time.timeScale);
    }
}
