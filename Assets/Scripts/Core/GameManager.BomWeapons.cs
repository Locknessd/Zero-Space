using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class GameManager
{
    [Header("BOM weapon IDs 0-9 (wire protocol, independent of legacy slots)")]
    public BomWeaponPool[] bomWeaponPools = BomWeaponProtocol.Defaults();
    [Header("RAGE ordinary attacks (paired, unarmed, one contact)")]
    public string[] bomRageAttackActions = {
        "Light_1", "Light_3", "Light_JPBOM", "Light_SIHO",
        "SlapFace_Sequence1", "SlapFace_Sequence2", "KickGroin_Sequence1", "KickGroin_Sequence2"
    };
    [Tooltip("Use the BE slot table when slot is present; otherwise accept an explicit weaponId.")]
    public bool bomAllowLegacySlotFallback = true;
    [Tooltip("Reserve for approach/network jitter. Never retime or fabricate server hits.")]
    [Min(0)] public float bomActionSafetySeconds = .5f;
    private readonly System.Random _bomVisualRandom = new System.Random();
    private readonly Dictionary<int, string> _bomPreviousMoves = new Dictionary<int, string>();

    public IEnumerable<CombatTripletData> BomMoves(PlayerUI.Side side, BomWeaponId weapon)
    {
        var pool = Array.Find(bomWeaponPools ?? Array.Empty<BomWeaponPool>(), p => p != null && p.weaponId == weapon);
        var names = new HashSet<string>();
        foreach (string name in pool?.animations ?? Array.Empty<string>())
        {
            var move = FindCombatAction(side, name);
            if (move != null && names.Add(move.moveName) && BomMoveMatchesWeapon(move, weapon)) yield return move;
        }
    }

    public static bool BomMoveMatchesWeapon(CombatTripletData move, BomWeaponId weapon)
    {
        if (move == null || !move.IsValid || move.skill != BattleSkill.None ||
            move.sourcePair == null || !move.sourcePair.Valid) return false;
        var expected = new[] {
            TrumpWeaponManager.WeaponType.None, TrumpWeaponManager.WeaponType.TwoHandedAxe,
            TrumpWeaponManager.WeaponType.Assassin, TrumpWeaponManager.WeaponType.DualDaggers,
            TrumpWeaponManager.WeaponType.GreatSword, TrumpWeaponManager.WeaponType.Katana,
            TrumpWeaponManager.WeaponType.Spear, TrumpWeaponManager.WeaponType.WarriorShield,
            TrumpWeaponManager.WeaponType.GunSword, TrumpWeaponManager.WeaponType.GreatSword
        };
        if ((int)weapon < 0 || (int)weapon >= expected.Length || move.weapon != expected[(int)weapon]) return false;
        bool execution = move.moveName.StartsWith("Frank_GreatSword_Attack_", StringComparison.Ordinal);
        if (weapon == BomWeaponId.ExecutionGreatsword) return execution;
        if (weapon == BomWeaponId.FrankGreatsword) return !execution;
        return true;
    }

    private bool TrySelectBomMove(JObject action, PlayerUI.Side side, out CombatTripletData selected,
        out BomWeaponId weapon, out string error)
    {
        selected = null;
        weapon = BomWeaponId.None;
        error = "";
        if (action.Value<string>("kind") == "ULTIMATE")
        {
            selected = FindCombatAction(side, bomUltimateAction);
            if (selected == null) error = "ULTIMATE animation is not registered.";
            else if (_bom.IsRage)
            {
                var timeline = battleSfx ? battleSfx.bank : battleVfx ? battleVfx.timeline : null;
                var contacts = BattleHitDamageSequence.ContactTimes(timeline ? timeline.FindMove(selected) : null,
                    BomAnimationTimeline.Duration(selected));
                if (contacts.Length != 3)
                {
                    error = "RAGE Ultimate requires an authored three-contact animation.";
                    selected = null;
                }
            }
            return selected != null;
        }
        if (!_bom.TryReadAttack(action, bomAllowLegacySlotFallback, out bool ordinary, out weapon, out error))
            return false;
        int requiredContacts = _bom.RequiredContactCount(action);
        string pinned = action.Value<string>("animationId");
        var candidates = new List<CombatTripletData>();
        var names = new List<string>();
        var availableContacts = new HashSet<int>();
        var bank = battleSfx ? battleSfx.bank : battleVfx ? battleVfx.timeline : null;
        double remaining = ((action.Value<long?>("deadline") ?? long.MaxValue) - (double)_bom.ServerNow) / 1000;
        var pool = ordinary ? BomRageMoves(side) : BomMoves(side, weapon);
        foreach (var move in pool)
        {
            if (!string.IsNullOrEmpty(pinned) && move.moveName != pinned) continue;
            var contacts = BattleHitDamageSequence.ContactTimes(bank ? bank.FindMove(move) : null,
                BomAnimationTimeline.Duration(move));
            availableContacts.Add(contacts.Length);
            if (contacts.Length == 0 || requiredContacts > 0 && contacts.Length != requiredContacts ||
                BomAnimationTimeline.EstimatedTotal(move) + bomActionSafetySeconds > remaining) continue;
            candidates.Add(move);
            names.Add(move.moveName);
        }
        int key = ordinary ? 100 + (int)side : (int)side * 10 + (int)weapon;
        _bomPreviousMoves.TryGetValue(key, out string previous);
        int index = BomWeaponProtocol.Choose(names, previous, _bomVisualRandom);
        if (index < 0)
        {
            error = "No compatible animation: weaponId=" + (int)weapon +
                (string.IsNullOrEmpty(pinned) ? "" : ", animationId=" + pinned) +
                " requiredContacts=" + requiredContacts + " availableContacts=" + string.Join(",", availableContacts) +
                ". Check hitTimeline, weapon pool, animationId and deadline.";
            return false;
        }
        selected = candidates[index];
        _bomPreviousMoves[key] = selected.moveName;
        if (Application.isPlaying)
            Debug.Log("[BOM] Selected slot=" + (action["slot"]?.ToString() ?? "none") +
                " weaponPool=" + weapon + " animation=" + selected.moveName);
        return true;
    }

    private IEnumerable<CombatTripletData> BomRageMoves(PlayerUI.Side side)
    {
        foreach (string id in bomRageAttackActions ?? Array.Empty<string>())
        {
            var move = FindCombatAction(side, id);
            if (move != null && BomMoveMatchesWeapon(move, BomWeaponId.None)) yield return move;
        }
    }
}
