using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Owns the supplied layered HUD while retaining legacy data bindings and gameplay callbacks.</summary>
public sealed class BomApprovedHudView : IDisposable
{
    private readonly List<(Graphic graphic, bool enabled)> legacyGraphics = new List<(Graphic, bool)>();
    private readonly BomApprovedFighterCard[] cards = new BomApprovedFighterCard[2];
    private readonly BomArenaHud hud;
    private readonly MemeBattleUI legacy;
    private readonly Text turn;
    private readonly Image noticeBackground;
    public RectTransform DesignRoot { get; }
    public Text Notice { get; }
    public BomApprovedHudSkin Skin { get; }
    public Text Details(int side) => cards[side].Details;

    public BomApprovedHudView(BomArenaHud owner, GameManager game, MemeBattleUI ui, BomApprovedHudSkin skin)
    {
        hud = owner;
        legacy = ui;
        Skin = skin;
        var canvas = hud.Root.GetComponentInParent<Canvas>();
        if (canvas)
            foreach (var graphic in canvas.GetComponentsInChildren<Graphic>(true))
            {
                if (graphic.transform.IsChildOf(hud.Root)) continue;
                if (IsCombatGraphic(graphic, ui)) continue;
                legacyGraphics.Add((graphic, graphic.enabled));
                graphic.enabled = false;
            }
        DesignRoot = Rect(hud.Root, "Approved HUD 1920x1080", new Vector2(.5f, .5f), Vector2.zero,
            new Vector2(1920, 1080), new Vector2(.5f, .5f));
        cards[0] = new BomApprovedFighterCard(hud, game, ui, skin, DesignRoot, false);
        cards[1] = new BomApprovedFighterCard(hud, game, ui, skin, DesignRoot, true);
        var turnPanel = Sprite(DesignRoot, "Turn panel", skin.Get("turn_panel_center"),
            new Vector2(0, 1), new Vector2(skin.turn.x, -skin.turn.y), skin.turn.size, new Vector2(0, 1));
        turn = Text(owner, turnPanel.transform, "Turn value", 40, skin.font);
        var noticePanel = Sprite(DesignRoot, "Match notice background", skin.Get("notice_neutral"),
            new Vector2(0, 1), new Vector2(skin.notice.x, -skin.notice.y), skin.notice.size, new Vector2(0, 1));
        noticeBackground = noticePanel;
        Notice = Text(owner, noticePanel.transform, "Arena status", 42, skin.font);
        Notice.resizeTextForBestFit = true;
        Notice.resizeTextMinSize = 28;
        Notice.resizeTextMaxSize = 42;
        Notice.text = "WAITING FOR THE NEXT BATTLE";
        Reflow();
    }

    public void Refresh(BomBattleState state)
    {
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "A" : "B";
            var display = state.Display(side);
            cards[i].Refresh(state.Side(side), display.hp, display.block, state.MaxHp, state.IsRage);
        }
        turn.text = "TURN " + state.TurnNo;
    }

    public void Animate(float time)
    {
        foreach (var card in cards) card.Animate(time);
        if (noticeBackground) noticeBackground.enabled = !string.IsNullOrEmpty(Notice.text);
        if (noticeBackground && noticeBackground.enabled)
        {
            string text = Notice.text ?? "";
            string key = text.Contains("WINS") ? (text.Contains("FIGHTER B") ? "notice_win_right" : "notice_win_left") :
                text.Contains("DYING") || text.Contains("KO") ? "notice_danger" : "notice_neutral";
            noticeBackground.sprite = Skin.Get(key);
        }
        HideLegacyResourceFeedback();
    }

    private void HideLegacyResourceFeedback()
    {
        // Legacy feedback updates its damage-chip enabled flag each frame. Keep its old bar art hidden.
        if (legacy && legacy.hudFeedback)
        {
            if (legacy.hudFeedback.leftChip) legacy.hudFeedback.leftChip.enabled = false;
            if (legacy.hudFeedback.rightChip) legacy.hudFeedback.rightChip.enabled = false;
        }
    }

    private static bool IsCombatGraphic(Graphic graphic, MemeBattleUI ui)
    {
        if (!ui) return false;
        if (graphic.GetComponentInParent<BattleSpeechBubble>(true)) return true;
        if (ui.comicCutIn && ui.comicCutIn.band && graphic.transform.IsChildOf(ui.comicCutIn.band)) return true;
        if (ui.knockout && ui.knockout.group && graphic.transform.IsChildOf(ui.knockout.group.transform)) return true;
        if (graphic == ui.left?.damageText || graphic == ui.right?.damageText ||
            graphic == ui.left?.speechBubbleText || graphic == ui.right?.speechBubbleText) return true;
        var feedback = ui.hudFeedback;
        return feedback && (graphic == feedback.leftCritical || graphic == feedback.rightCritical ||
            graphic == feedback.leftCombo || graphic == feedback.rightCombo);
    }

    public void Reflow()
    {
        if (!hud.Root || !DesignRoot) return;
        float scale = Mathf.Min(hud.Root.rect.width / 1920f, hud.Root.rect.height / 1080f);
        if (scale <= 0) scale = 1;
        DesignRoot.localScale = Vector3.one * scale;
        HideLegacyResourceFeedback();
    }

    public void Dispose()
    {
        foreach (var card in cards) card.Dispose();
        foreach (var entry in legacyGraphics) if (entry.graphic) entry.graphic.enabled = entry.enabled;
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 position,
        Vector2 size, Vector2 pivot)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = pivot;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    public static Image Sprite(Transform parent, string name, Sprite sprite, Vector2 anchor,
        Vector2 position, Vector2 size, Vector2 pivot)
    {
        var rect = Rect(parent, name, anchor, position, size, pivot);
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.color = Color.white;
        image.raycastTarget = false;
        if (sprite && sprite.border.sqrMagnitude > 0) image.type = Image.Type.Sliced;
        return image;
    }

    public static Text Text(BomArenaHud owner, Transform parent, string name, int size, Font font = null)
    {
        var text = owner.Label(parent, name, "", Vector2.zero, Vector2.zero, size, TextAnchor.MiddleCenter);
        if (font) text.font = font;
        text.fontStyle = FontStyle.Bold;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(12, 0);
        text.rectTransform.offsetMax = new Vector2(-12, 0);
        text.supportRichText = false;
        var outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0, 0, 0, .65f);
        outline.effectDistance = new Vector2(.5f, -.5f);
        return text;
    }
}
