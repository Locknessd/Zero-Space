using System;
using System.Collections;
using FrankRetarget;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class GameManager
{
    [HideInInspector]
    public string[] bomSlotActions = {
        "Heavy_8", "Heavy_2", "Heavy_7", "combo_02", "Heavy_Katana",
        "Heavy_Assassin", "SlapFace_Sequence1", "Frank_GreatSword_Attack_Execution1", "Heavy_6", "Heavy_5"
    };
    [Header("BOM Ultimate")]
    public string bomUltimateAction = "Rage_Ultimate";

    public CombatTripletData BomMove(PlayerUI.Side side, int? slot)
    {
        if (!slot.HasValue) return FindCombatAction(side, bomUltimateAction);
        if (!BomWeaponProtocol.TryRead(new JObject { ["slot"] = slot.Value }, true, out var weapon, out _))
            return null;
        foreach (var move in BomMoves(side, weapon)) return move;
        return null;
    }

    private IEnumerator PlayBomAction(JObject action)
    {
        string actor = action.Value<string>("actor");
        string target = action.Value<string>("target");
        if (_bom.Side(actor) == null || _bom.Side(target) == null || actor == target)
        {
            Debug.LogError("[BOM] Invalid ACTION_STARTED actor/target: " + actor + " -> " + target);
            yield break;
        }
        var attacker = CombatFor(BomSide(actor));
        var defender = CombatFor(BomSide(target));
        if (!TrySelectBomMove(action, BomSide(actor), out var move, out var weaponId, out string selectionError))
        {
            Debug.LogError("[BOM] " + selectionError);
            yield break;
        }
        string actionId = action.Value<string>("actionId");
        if (move == null || string.IsNullOrEmpty(actionId))
        {
            Debug.LogError("[BOM] Action has no valid animation or actionId; awaiting server timeout.");
            yield break;
        }
        var bank = battleSfx ? battleSfx.bank : battleVfx ? battleVfx.timeline : null;
        var profile = bank ? bank.FindMove(move) : null;
        float duration = BomAnimationTimeline.Duration(move);
        float[] contacts = BattleHitDamageSequence.ContactTimes(profile, duration);
        if (!BomDamagePlan.TryCreate(action, contacts.Length, out var damagePlan, out string damageError))
        {
            Debug.LogError("[BOM] " + damageError);
            yield break;
        }
        if (choreographAttackPositions && positioningController != null)
            yield return positioningController.MoveIntoRange(attacker, defender, move.attackRange);
        if (_bomAction != action) yield break;
        if (!attacker.ExecuteAttack(move, defender, false))
        {
            Debug.LogError("[BOM] Could not start " + move.moveName + "; waiting for server resync.");
            yield break;
        }
        if (action.Value<string>("kind") == "ULTIMATE")
            Duel?.Ultimate(actor == "A" ? 0 : 1, damagePlan.TotalHpLoss);
        _bom.BeginDistributedAction(actionId, target, damagePlan);
        bool skillPresentation = BomBattleState.UsesSkillPresentation(_bom.IsRage, action);
        Debug.Log("[BOM] Damage plan animation=" + move.moveName + " serverHits=" + damagePlan.ServerHitCount +
            " visualHits=" + damagePlan.VisualHitCount + " totalHpLoss=" + damagePlan.TotalHpLoss +
            " totalBlockLoss=" + damagePlan.TotalBlockLoss);
        var playback = attacker.SourcePlayback;
        if (playback != null)
        {
            playback.ShouldHoldReceiverDown = () => _bom.Display(target).hp <= 0;
            playback.HoldTerminalPoseOnComplete = BomBattleState.HoldBetweenActions(action);
        }
        // ExecuteAttack equips the exact move's authored prop/source rig, including execution-pack variants.
        if (skillPresentation) _bomWeaponVfx?.Begin(action, weaponId, move, attacker, defender);
        playback?.AllowLocalEscape(false);
        bool nearSent = false;
        int next = 0;
        int publishedServerHits = 0;
        Action<FrankBattlePairPlayback, float> tick = (source, seconds) => Present(seconds);
        if (playback != null) playback.TimelineAdvanced += tick;
        bool success = false;
        try
        {
            MortalKombatCamera.Instance?.OnCharacterAttack(attacker.Animator.transform);
            if (skillPresentation) _bomEffects?.BeginAction(action);
            Present(0);
            float elapsed = 0;
            while (attacker.IsBusy || defender.IsBusy)
            {
                if (_bomAction != action) yield break;
                if (_bom.ServerNow >= (action.Value<long?>("deadline") ?? long.MaxValue)) yield break;
                elapsed += Time.deltaTime;
                if (playback == null) Present(elapsed);
                // Remaining motion time follows the same slowed/held presentation clock as contact.
                // Recovery may add time; sending near_end is optional, completion always waits for both actors.
                float remaining = BomRemainingSeconds(playback, move, attacker, defender, elapsed, duration);
                if (remaining <= 1f && BomBattleState.ShouldSendNearEnd(action, nearSent))
                {
                    nearSent = true;
                    SendBomSignal("meme_battle_near_turn_end", action);
                }
                yield return null;
            }
            success = next == contacts.Length && attacker.LastSequenceSucceeded && defender.LastSequenceSucceeded;
            if (success && _bomAction == action)
            {
                if (BomBattleState.ShouldSendNearEnd(action, nearSent))
                {
                    nearSent = true;
                    SendBomSignal("meme_battle_near_turn_end", action);
                }
                _bomLastFinished = action.Value<string>("actionId");
                Debug.Log("[BOM] Animation completed action=" + actionId + " contacts=" + next);
                SendBomSignal("meme_battle_animation_ended", action, damagePlan.ServerHitCount);
                if (!BomBattleState.HoldBetweenActions(action))
                    positioningController?.FinishExchange(leftCombat, rightCombat);
                MortalKombatCamera.Instance?.EndAttackFocus();
            }
        }
        finally
        {
            if (playback != null) playback.TimelineAdvanced -= tick;
            if (!success && _bomAction == action)
            {
                _bom.EndDistributedAction(actionId);
                _bomHud?.Refresh();
                Debug.LogWarning("[BOM] Action interrupted; no animation_ended sent. Server deadline will recover.");
            }
        }

        void Present(float seconds)
        {
            while (_bomAction == action && next < contacts.Length && seconds >= contacts[next])
            {
                next++;
                var hit = damagePlan.VisualHit(next);
                long beforeHp = _bom.Display(target).hp;
                _bom.PresentDistributedHit(actionId, next);
                _bomHud?.Refresh();
                long contactLoss = Math.Max(0, beforeHp - _bom.Display(target).hp);
                PresentBomFinishingMotion(action, playback, move, beforeHp, _bom.Display(target).hp,
                    next, contacts.Length);
                bool strong = attacker.heavyCombatMoves != null && Array.IndexOf(attacker.heavyCombatMoves, move) >= 0 ||
                    action["modifiers"]?.Value<bool?>("crit") == true;
                _bomHud?.PresentContact(actionId, next, target, contactLoss, strong);
                _bomEffects?.Contact(action, hit, skillPresentation);
                if (skillPresentation) _bomWeaponVfx?.Contact(hit);
                int serverHits = damagePlan.ServerHitsThroughVisual(next);
                if (serverHits > publishedServerHits)
                {
                    publishedServerHits = serverHits;
                    SendBomSignal("meme_battle_hit_frame", action, serverHits);
                }
            }
        }
    }

    private static float BomRemainingSeconds(FrankBattlePairPlayback playback, CombatTripletData move,
        CharacterCombat attacker, CharacterCombat defender, float elapsed, float duration)
    {
        if (Time.timeScale <= 0) return float.PositiveInfinity;
        if (playback == null) return Mathf.Max(0, duration - elapsed) / Time.timeScale;
        float realRate = playback.PresentationRate * Time.timeScale;
        if (realRate <= 0) return float.PositiveInfinity;
        var pair = move.sourcePair;
        float standing = pair?.standingRecoverySeconds ?? 0;
        float recovery = Mathf.Max(pair?.attackerGetUp ? pair.attackerGetUp.length : standing,
            pair?.getUp ? pair.getUp.length : standing);
        if (!playback.IsRecovering)
            return (Mathf.Max(0, playback.Duration - playback.SampleTime) + recovery) / realRate;
        return Mathf.Max(Remaining(attacker), Remaining(defender)) / realRate;

        float Remaining(CharacterCombat fighter)
        {
            if (!fighter.IsBusy || !fighter.Animator) return 0;
            var info = fighter.Animator.GetCurrentAnimatorStateInfo(0);
            if (info.IsName("Base Layer.GetUp")) return info.length * Mathf.Clamp01(1 - info.normalizedTime);
            if (info.IsName("Base Layer.Idle") && fighter.idleAnim)
                return Mathf.Max(0, standing - info.normalizedTime * fighter.idleAnim.length);
            return recovery;
        }
    }
}
