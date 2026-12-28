using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Server-driven HUD with supplied artwork; original HP data bindings remain intact.</summary>
public sealed partial class BomArenaHud : MonoBehaviour
{
    private readonly Text[] information = new Text[2];
    private readonly BomStatusLabels[] statusLabels = new BomStatusLabels[2];
    private readonly BomResourceBars[] resources = new BomResourceBars[2];
    private readonly long?[] displayedHp = new long?[2];
    private readonly string[] recentKind = new string[2];
    private readonly string[] recentMessage = new string[2];
    private readonly float[] recentUntil = new float[2];
    private BomBattleState state;
    private MemeBattleUI ui;
    private Text notice;
    private Font font;
    private BomStatusVfx statusVfx;
    private BomApprovedHudView approved;
    private DuelHud duel;
    public BomApprovedHudView ApprovedView => approved;
    private bool cursorWasVisible;
    private long lastCountdownSecond = long.MinValue;
    public RectTransform Root { get; private set; }

    public void Initialize(GameManager game, MemeBattleUI legacy, BomBattleState presentation)
    {
        state = presentation;
        duel = game.Duel;
        ui = legacy;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        LoadCombatSettings();
        var canvas = legacy ? legacy.GetComponentInParent<Canvas>(true) : null;
        if (!canvas && legacy && legacy.left?.hpSlider)
            canvas = legacy.left.hpSlider.GetComponentInParent<Canvas>(true);
        if (!canvas && legacy && legacy.right?.hpSlider)
            canvas = legacy.right.hpSlider.GetComponentInParent<Canvas>(true);
        var textRoot = new GameObject("BOM information text", typeof(RectTransform));
        Root = (RectTransform)textRoot.transform;
        if (duel)
        {
            Root.SetParent(duel.layout, false);
            Root.anchorMin = Vector2.zero;
            Root.anchorMax = Vector2.one;
            Root.offsetMin = Root.offsetMax = Vector2.zero;
        }
        else if (canvas)
        {
            Root.SetParent(canvas.transform, false);
            Root.anchorMin = Vector2.zero;
            Root.anchorMax = Vector2.one;
            Root.offsetMin = Root.offsetMax = Vector2.zero;
        }
        else
        {
            Root.SetParent(transform, false);
            textRoot.AddComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = textRoot.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            Debug.LogError("[BOM HUD] Missing authored UI/Canvas. Assign MemeBattleUI; no replacement HP bar created.");
        }
        if (ui)
        {
            PrepareSlot(ui.left, "FIGHTER A");
            PrepareSlot(ui.right, "FIGHTER B");
            foreach (var label in new[] { ui.timerText, ui.roundNumberText, ui.multiplierText, ui.finalTotalsText })
                if (label) label.gameObject.SetActive(false);
            if (ui.resultPanel) ui.resultPanel.SetActive(false);
        }
        Canvas.ForceUpdateCanvases();
        var skin = Resources.Load<BomApprovedHudSkin>("Bom/ApprovedHudSkin");
        if (duel)
        {
            for (int i = 0; i < 2; i++)
                statusLabels[i] = new BomStatusLabels(this, null, i == 1, skin, Root);
        }
        else if (skin)
        {
            approved = new BomApprovedHudView(this, game, ui, skin);
            information[0] = approved.Details(0);
            information[1] = approved.Details(1);
            notice = approved.Notice;
        }
        else
        {
            SizeRendererLabels();
            resources[0] = new BomResourceBars(this, ui ? ui.left : null, false);
            resources[1] = new BomResourceBars(this, ui ? ui.right : null, true);
            information[0] = BuildInformation(ui ? ui.left : null, false);
            information[1] = BuildInformation(ui ? ui.right : null, true);
            notice = Label(Root, "Arena status", "WAITING FOR THE NEXT BATTLE", Vector2.zero,
                new Vector2(1000, 50), 28, TextAnchor.MiddleCenter);
            notice.gameObject.AddComponent<Outline>().effectColor = Color.black;
            notice.rectTransform.anchorMin = notice.rectTransform.anchorMax = new Vector2(.5f, .7f);
            notice.rectTransform.pivot = new Vector2(.5f, .5f);
        }
        Canvas.willRenderCanvases += Reflow;
        for (int i = 0; i < 2; i++)
            if (!duel)
                statusLabels[i] = new BomStatusLabels(this, information[i], i == 1, skin, approved?.DesignRoot);
        if (game.roundManager) game.roundManager.enabled = false;
#if !UNITY_EDITOR
        foreach (var panel in FindObjectsByType<BattleAnimationTestPanel>(FindObjectsInactive.Include))
            if (panel.gameObject.scene == game.gameObject.scene) panel.enabled = false;
#endif
        foreach (var selector in FindObjectsByType<BattleCharacterSelector>(FindObjectsInactive.Include))
            if (selector.gameObject.scene == game.gameObject.scene) selector.enabled = false;
        cursorWasVisible = Cursor.visible;
#if !UNITY_EDITOR
        if (Application.isPlaying) Cursor.visible = false;
#endif
        statusVfx = game.GetComponent<BomStatusVfx>();
        if (!statusVfx) statusVfx = game.gameObject.AddComponent<BomStatusVfx>();
        statusVfx.Initialize(game);
        InitializeStartBanner(skin);
        InitializeCombatPresentation(skin);
        Refresh();
    }

    private static void PrepareSlot(MemeBattleUI.FighterSlot slot, string name)
    {
        if (slot == null) return;
        if (slot.root) slot.root.SetActive(true);
        foreach (var component in new Component[] { slot.nameText, slot.healthText, slot.hpSlider, slot.damageText })
            if (component) component.gameObject.SetActive(true);
        if (slot.nameText) slot.nameText.text = name;
        if (slot.speechBubble) slot.speechBubble.gameObject.SetActive(false);
        else if (slot.speechBubbleText) slot.speechBubbleText.gameObject.SetActive(false);
        if (slot.memeResultObject) slot.memeResultObject.SetActive(false);
    }

    private Text BuildInformation(MemeBattleUI.FighterSlot slot, bool right)
    {
        var label = Label(Root, right ? "Fighter B details" : "Fighter A details", "", Vector2.zero,
            new Vector2(480, 125), 22, right ? TextAnchor.UpperRight : TextAnchor.UpperLeft);
        label.gameObject.AddComponent<Outline>().effectColor = Color.black;
        var rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.pivot = new Vector2(0, 1);
        if (slot?.hpSlider)
        {
            var bars = resources[right ? 1 : 0];
            rect.anchoredPosition = new Vector2(bars.Left, bars.Bottom - 6);
            rect.sizeDelta = new Vector2(Mathf.Max(180, bars.Width), 125);
            if (slot.healthText && slot.healthText.font) label.font = slot.healthText.font;
        }
        else rect.anchoredPosition = new Vector2(right ? 100 : -600, Root.rect.height * .4f);
        return label;
    }

    public void SetNotice(string value)
    {
        if (!string.IsNullOrEmpty(value)) startBanner?.Cancel();
        duel?.Notice(value);
        if (notice) notice.text = value;
        approved?.Animate(Time.unscaledTime);
    }

    public void ShowStatus(string side, string kind, string caption)
    {
        int index = side == "A" ? 0 : side == "B" ? 1 : -1;
        if (index < 0 || string.IsNullOrEmpty(kind)) return;
        recentKind[index] = kind;
        recentMessage[index] = caption;
        recentUntil[index] = Time.unscaledTime + 2;
        if (state != null) RefreshInformation();
    }

    public void PlayHealing(string side)
    {
        if (statusVfx) statusVfx.PlayHealing(side);
    }

    public void ClearEffects()
    {
        ClearStatusMessages();
        if (statusVfx) statusVfx.Clear();
    }

    public void ClearStatusMessages()
    {
        for (int i = 0; i < 2; i++)
        {
            recentKind[i] = recentMessage[i] = null;
            recentUntil[i] = 0;
        }
        if (state != null) RefreshInformation();
    }

    public void Refresh()
    {
        if (state == null) return;
        for (int i = 0; i < 2; i++)
        {
            var fighter = state.Side(i == 0 ? "A" : "B");
            var values = state.Display(i == 0 ? "A" : "B");
            var side = i == 0 ? MemeBattleUI.Side.Left : MemeBattleUI.Side.Right;
            bool changed = displayedHp[i].HasValue && displayedHp[i].Value != values.hp;
            bool damaged = changed && values.hp < displayedHp[i].Value;
            if (state.MaxHp > 0)
                ui?.UpdateServerHealth(side, values.hp, state.MaxHp, changed && approved == null, damaged);
            displayedHp[i] = values.hp;
            if (fighter.Threshold > 0) ui?.UpdateRage(side, fighter.Energy, fighter.Threshold);
            resources[i]?.Refresh(values.block, state.MaxHp, fighter.Energy, fighter.Threshold, fighter.Level, state.IsRage);
        }
        duel?.ServerState(state);
        approved?.Refresh(state, quietHealth);
        quietHealth = false;
        RefreshInformation();
    }

    private void RefreshInformation()
    {
        for (int i = 0; i < 2; i++)
        {
            if (!duel && !information[i]) continue;
            string name = i == 0 ? "A" : "B";
            var fighter = state.Side(name);
            string condition = fighter.Condition == "DYING"
                ? "DYING " + Math.Max(0, (state.DyingDeadline - state.ServerNow) / 1000) + "s"
                : fighter.Condition ?? "";
            if (information[i]) information[i].text = approved != null ? condition : "RESCUES " + fighter.Rescues +
                "  |  TURN " + state.TurnNo +
                (condition.Length > 0 ? "\n" + condition : "");
            statusLabels[i]?.Refresh(state.IsRage ? null : fighter.Status, state.TurnNo,
                recentUntil[i] > Time.unscaledTime ? recentKind[i] : null, recentMessage[i]);
            if (statusVfx)
            {
                if (state.IsRage) statusVfx.SyncRage(name, fighter.UltimateReady, fighter.Condition);
                else statusVfx.Sync(name, fighter.Status, state.TurnNo, fighter.Condition);
            }
        }
    }

    private void Update()
    {
        if (state == null) return;
        for (int i = 0; i < resources.Length; i++) resources[i]?.Animate(Time.unscaledTime);
        approved?.Animate(Time.unscaledTime, Time.unscaledDeltaTime);
        AdvanceCombatPresentation(Time.unscaledDeltaTime);
        bool refresh = false;
        for (int i = 0; i < 2; i++)
            if (recentUntil[i] > 0 && Time.unscaledTime >= recentUntil[i])
            {
                recentUntil[i] = 0;
                recentKind[i] = recentMessage[i] = null;
                refresh = true;
            }
        if (state.A.Condition == "DYING" || state.B.Condition == "DYING")
        {
            long second = state.ServerNow / 1000;
            if (second != lastCountdownSecond) refresh = true;
            lastCountdownSecond = second;
        }
        if (refresh) RefreshInformation();
    }

    public static string Hp(long centi) => (Math.Max(0, centi) / 100).ToString("N0", CultureInfo.InvariantCulture);

    public Text Label(Transform parent, string name, string text, Vector2 position, Vector2 size, int fontSize,
        TextAnchor alignment = TextAnchor.MiddleLeft, Color? color = null)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<Text>();
        label.font = font;
        label.fontSize = fontSize;
        label.fontStyle = FontStyle.Bold;
        label.alignment = alignment;
        label.color = color ?? Color.white;
        label.text = text;
        label.raycastTarget = false;
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0, 1);
        label.rectTransform.pivot = new Vector2(0, 1);
        label.rectTransform.anchoredPosition = position;
        label.rectTransform.sizeDelta = size;
        return label;
    }

    private void OnDestroy()
    {
        DisposeCombatPresentation();
        Canvas.willRenderCanvases -= Reflow;
        approved?.Dispose();
        if (Application.isPlaying) Cursor.visible = cursorWasVisible;
        foreach (var bars in resources) bars?.Dispose();
        if (statusVfx) statusVfx.Clear();
        if (Root)
        {
            if (Application.isPlaying) Destroy(Root.gameObject);
            else DestroyImmediate(Root.gameObject);
        }
    }
}
