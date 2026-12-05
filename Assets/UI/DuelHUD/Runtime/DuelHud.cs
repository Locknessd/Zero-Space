using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class DuelHud : MonoBehaviour
{
    [Serializable]
    public struct Headshot
    {
        public string id;
        public Sprite portrait;
        public Color accent;
    }

    public DuelFighterHud[] fighters;
    public Headshot[] roster;
    public RectTransform layout;
    public TMP_Text clock;
    public TMP_Text clockMode;
    public TMP_Text matchStatus;
    public Image[] seals;
    public Canvas surface;

    GameManager game;
    BomBattleState server;
    string matchId;
    int turn = -1;
    int winner = -1;
    bool completeHistory;
    long closesAt;
    long beganAt;
    long clockSecond = long.MinValue;
    long dyingDeadline;
    float announced;
    string announcement;
    Canvas oldCanvas;

    public void Bind(GameManager owner, MemeBattleUI ui)
    {
        game = owner;
        surface.worldCamera = Camera.main;
        surface.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1;
        if (ui)
        {
            ui.duel = this;
            oldCanvas = ui.left.hpSlider ? ui.left.hpSlider.GetComponentInParent<Canvas>(true) : null;
            if (oldCanvas) oldCanvas.enabled = false;
            Hide(ui.roundNumberText);
            Hide(ui.timerText);
            Hide(ui.left.damageText);
            Hide(ui.right.damageText);
        }
        if (owner.roundManager) owner.roundManager.duel = this;
        ResetBout(false);
        Identity(0);
        Identity(1);
        Resize();
    }

    static void Hide(Graphic graphic)
    {
        if (graphic) graphic.enabled = false;
    }

    public void Identity(int index)
    {
        if (!game) return;
        var side = index == 0 ? PlayerUI.Side.Left : PlayerUI.Side.Right;
        var entry = game.characterCatalog ? game.characterCatalog.Find(game.CurrentCharacter(side)) : null;
        if (entry == null) return;
        var art = Array.Find(roster, r => r.id == entry.id);
        fighters[index].IdentityAccent = art.portrait ? art.accent : fighters[index].accent;
        fighters[index].Identity(entry.displayName, art.portrait ? art.portrait : entry.portrait);
    }

    public void ResetBout(bool observedStart)
    {
        completeHistory = observedStart;
        winner = -1;
        turn = -1;
        closesAt = dyingDeadline = 0;
        beganAt = observedStart ? Now : 0;
        clockSecond = long.MinValue;
        announcement = null;
        foreach (var card in fighters) card.ResetCard();
        foreach (var seal in seals) seal.color = new Color(.35f, .40f, .43f);
        clock.text = "—";
        clockMode.text = observedStart ? "ELAPSED" : "BOUT";
        matchStatus.text = observedStart ? "FIGHT" : "STANDBY";
        if (observedStart) Announce("FIGHT");
    }

    public void ServerBoundary(BomBattleState state, bool start)
    {
        bool continuing = !start && matchId != null && matchId == state.MatchId;
        server = state;
        if (continuing)
        {
            completeHistory = false;
            foreach (var card in fighters) card.ApplyNextStateQuietly();
            return;
        }
        matchId = state.MatchId;
        ResetBout(start);
    }

    public void ServerState(BomBattleState state)
    {
        if (server == null || matchId != state.MatchId) ServerBoundary(state, false);
        if (string.IsNullOrEmpty(state.MatchId)) return;
        for (int i = 0; i < 2; i++)
        {
            string key = i == 0 ? "A" : "B";
            var data = state.Side(key);
            var value = state.Display(key);
            fighters[i].SetHealth(value.hp, state.MaxHp, true, false);
            fighters[i].SetEnergy(data.Energy, data.Threshold, data.Level, false);
            fighters[i].SetDefense(value.block, data.Rescues, data.Condition, !state.IsRage);
        }
        long deadline = state.A.Condition == "DYING" || state.B.Condition == "DYING" ? state.DyingDeadline : 0;
        if (deadline != dyingDeadline) clockSecond = long.MinValue;
        dyingDeadline = deadline;
        SetTurn(state.TurnNo);
    }

    public void SetTurn(int number)
    {
        if (turn == number || winner >= 0) return;
        turn = number;
        if (string.IsNullOrEmpty(announcement)) RestingStatus();
    }

    public void Deadline(int number, long milliseconds)
    {
        closesAt = milliseconds;
        clockSecond = long.MinValue;
        SetTurn(number);
    }

    public void StopClock()
    {
        closesAt = 0;
        clockSecond = long.MinValue;
    }

    public void Ultimate(int side, long damage)
    {
        fighters[side].Activate(damage);
        Announce("ULTIMATE");
    }

    public void Finish(int side)
    {
        if (side < 0 || side > 1 || winner == side) return;
        winner = side;
        var victor = fighters[side];
        bool perfect = completeHistory && victor.HasHealth && !victor.TookDamage && victor.Health == victor.Maximum;
        for (int i = 0; i < 2; i++)
        {
            fighters[i].Finish(i == side, perfect);
            seals[i].color = i == side ? new Color(1,.81f,.42f) : new Color(.58f,.23f,.24f);
        }
        announcement = null;
        clockMode.text = "RESULT";
        clock.text = "FT";
        matchStatus.text = perfect ? "PERFECT" : "FINAL";
        announced = Time.unscaledTime;
    }

    public void Notice(string message)
    {
        if (winner >= 0) return;
        if (message == "BATTLE ENDED")
        {
            matchStatus.text = "FINAL";
            announcement = null;
        }
        else if (!string.IsNullOrEmpty(message) && message.Contains("WAITING"))
            matchStatus.text = "STANDBY";
    }

    void Announce(string value)
    {
        announcement = value;
        announced = Time.unscaledTime;
        matchStatus.text = value;
    }

    void RestingStatus()
    {
        matchStatus.text = turn > 0 ? "TURN  " + turn.ToString("00") : beganAt > 0 ? "LIVE" : "STANDBY";
    }

    long Now => server != null ? server.ServerNow : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    void Update()
    {
        float t = Time.unscaledTime;
        foreach (var card in fighters) card.Animate(t, Time.unscaledDeltaTime);
        if (announcement != null && t - announced > .95f)
        {
            announcement = null;
            RestingStatus();
        }
        matchStatus.rectTransform.localScale = Vector3.one * (1 + .14f * Mathf.Clamp01(1-(t-announced)/.36f));
        if (winner >= 0) return;
        long deadline = dyingDeadline > 0 ? dyingDeadline : closesAt;
        long seconds = deadline > 0 ? Math.Max(0,(deadline-Now+999)/1000) :
            beganAt > 0 ? Math.Max(0,(Now-beganAt)/1000) : -1;
        if (seconds == clockSecond) return;
        clockSecond = seconds;
        clockMode.text = dyingDeadline > 0 ? "RESCUE" : deadline > 0 ? "TIME" : beganAt > 0 ? "ELAPSED" : "BOUT";
        clock.text = seconds < 0 ? "—" : seconds < 100 ? seconds.ToString("00") :
            (seconds/60).ToString() + ":" + (seconds%60).ToString("00");
    }

    void OnRectTransformDimensionsChange() => Resize();

    void Resize()
    {
        if (!layout || !(transform is RectTransform root)) return;
        Vector2 size = root.rect.size;
        float scale = Mathf.Min(size.x / 1920f, size.y / 1080f);
        if (scale <= 0) return;
        layout.localScale = Vector3.one * scale;
        layout.sizeDelta = size / scale;
    }

    void OnDestroy()
    {
        if (oldCanvas) oldCanvas.enabled = true;
    }
}
