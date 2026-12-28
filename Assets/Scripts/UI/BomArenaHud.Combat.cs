using Newtonsoft.Json.Linq;
using UnityEngine;

public sealed partial class BomArenaHud
{
    [SerializeField] private BomCombatPresentationSettings combatPresentation;
    private bool ownsPresentationSettings, quietHealth;
    private readonly BomCombatPresentationGate combatGate = new BomCombatPresentationGate();
    private BomDamageNumbers damageNumbers;
    private BomKoCinematic cinematic;
    private string resultCaption;
    public BomCombatPresentationSettings CombatSettings => combatPresentation;
    public bool UsesCombatHealth => approved != null;
    public BomKoCinematic Cinematic => cinematic;
    public int ActiveDamageNumbers => damageNumbers?.ActiveCount ?? 0;

    private void LoadCombatSettings()
    {
        if (!combatPresentation)
            combatPresentation = Resources.Load<BomCombatPresentationSettings>("Bom/CombatPresentation");
        if (combatPresentation) return;
        combatPresentation = ScriptableObject.CreateInstance<BomCombatPresentationSettings>();
        ownsPresentationSettings = true;
    }

    private void InitializeCombatPresentation(BomApprovedHudSkin skin)
    {
        RectTransform design = approved?.DesignRoot ?? Root;
        Font face = skin && skin.font ? skin.font : font;
        damageNumbers = new BomDamageNumbers(this, design, face, combatPresentation);
        cinematic = BomKoCinematic.Create(this, design, face, combatPresentation);
        cinematic.Completed += FinishKoNotice;
        quietHealth = true;
    }

    public void SynchronizeCombatPresentation(string matchId)
    {
        bool changed = combatGate.Observe(matchId);
        quietHealth = true;
        damageNumbers?.Clear();
        if (!changed) return;
        resultCaption = null;
        cinematic?.Cancel();
    }

    public void PresentContact(string actionId, int hitIndex, string target, long hpLoss, bool heavy)
    {
        if (!combatGate.Hit(actionId, hitIndex) || hpLoss <= 0) return;
        int side = target == "A" ? 0 : target == "B" ? 1 : -1;
        if (side < 0 || approved == null) return;
        var bar = approved.HealthBar(side);
        bar.Impact(hpLoss, heavy);
        damageNumbers?.Spawn(bar, hpLoss, heavy);
    }

    public void PresentMatchResult(string matchId, JObject payload, bool animate)
    {
        if (combatGate.MatchId != matchId) SynchronizeCombatPresentation(matchId);
        bool ko = BomCombatPresentationGate.IsKnockout(payload);
        resultCaption = ko ? "FIGHTER " + payload.Value<string>("winner") + " WINS" : "BATTLE ENDED";
        bool play = combatGate.Result(payload, animate);
        if (play && cinematic)
        {
            SetNotice("");
            int loser = payload.Value<string>("winner") == "A" ? 1 : 0;
            approved?.HealthBar(loser).Impact(state.MaxHp, true);
            cinematic.Play(resultCaption, GetComponent<GameManager>()?.battleSfx);
        }
        else if (!cinematic || !cinematic.IsVisible) SetNotice(resultCaption);
    }

    private void FinishKoNotice()
    {
        if (this && resultCaption != null) SetNotice(resultCaption);
    }

    private void AdvanceCombatPresentation(float delta)
    {
        damageNumbers?.Advance(delta);
        cinematic?.Advance(delta);
    }

    private void DisposeCombatPresentation()
    {
        damageNumbers?.Clear();
        if (cinematic) cinematic.Cancel();
        if (!ownsPresentationSettings || !combatPresentation) return;
        if (Application.isPlaying) Destroy(combatPresentation);
        else DestroyImmediate(combatPresentation);
    }

    private void OnDisable()
    {
        quietHealth = true;
        damageNumbers?.Clear();
        if (cinematic) cinematic.Cancel();
    }
}
