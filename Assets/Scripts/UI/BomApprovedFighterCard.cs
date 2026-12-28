using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Exact v2 logical geometry; 2x sprite canvases are never squeezed independently.</summary>
public sealed class BomApprovedFighterCard : IDisposable
{
    private readonly BomArenaHud hud;
    private readonly GameManager game;
    private readonly MemeBattleUI ui;
    private readonly BomApprovedHudSkin skin;
    private readonly bool right;
    private readonly RectTransform root;
    private readonly Image portrait;
    private readonly BomHealthBarView hp;
    private readonly BomApprovedResourceBar shield, ultimate;
    private readonly Image ultimateTip;
    private readonly Text nameText, rescuesText;
    private float ultimateFraction;
    public Text Details { get; }
    public BomHealthBarView HealthBar => hp;

    public BomApprovedFighterCard(BomArenaHud owner, GameManager manager, MemeBattleUI legacy,
        BomApprovedHudSkin approvedSkin, RectTransform design, bool alignRight)
    {
        hud = owner;
        game = manager;
        ui = legacy;
        skin = approvedSkin;
        right = alignRight;
        root = BomApprovedHudView.Rect(design, right ? "Approved fighter B" : "Approved fighter A",
            new Vector2(right ? 1 : 0, 1), new Vector2(right ? -28 : 28, -24),
            new Vector2(805, 252), new Vector2(right ? 1 : 0, 1));
        var mask = Picture("Portrait mask", "avatar_mask", skin.avatar);
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        portrait = BomApprovedHudView.Sprite(mask.transform, "Dynamic portrait", null, new Vector2(.5f, .5f),
            Vector2.zero, skin.avatar.size, new Vector2(.5f, .5f));
        portrait.preserveAspect = true;
        string side = right ? "right" : "left";
        Picture("Avatar frame", "avatar_frame_" + side, skin.avatar);
        // Names are standalone text above HP; retain the skin's text alignment without its long nameplate art.
        var titleRect = Local(skin.nameplate);
        var title = BomApprovedHudView.Rect(root, "Fighter name anchor", new Vector2(0, 1),
            titleRect.position, titleRect.size, new Vector2(0, 1));
        nameText = Label(title, "Fighter name", 36, skin.ItemFor("nameplate_" + side));
        nameText.alignment = right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        var healthRect = Local(skin.hp);
        hp = BomHealthBarView.Create(hud, root, healthRect.position, healthRect.size,
            right, skin.font, hud.CombatSettings);
        shield = Bar("Shield", "shield", "shield_fill_blue", skin.shield, 30);
        ultimate = Bar("Ultimate", "ult", "ult_fill_yellow", skin.ultimate, 30);
        ultimate.SetVisible(false);
        ultimateTip = Picture("Ultimate ready highlight", "ult_ready_highlight", skin.ultimate);
        ultimateTip.gameObject.SetActive(false);
        var rescue = Picture("Rescue panel", "rescues_chip_" + side, skin.rescues);
        BomApprovedHudView.Sprite(rescue.transform, "Rescue heart", skin.Get("rescue_heart"),
            new Vector2(0, .5f), new Vector2(21, 0), new Vector2(28, 28), new Vector2(.5f, .5f));
        var rescueCaption = Label(rescue.transform, "Rescue caption", 24, null);
        rescueCaption.text = "RESCUES";
        rescueCaption.resizeTextMinSize = 20;
        rescueCaption.rectTransform.offsetMin = new Vector2(39, 0);
        rescueCaption.rectTransform.offsetMax = new Vector2(-37, 0);
        rescuesText = Label(rescue.transform, "Rescue count", 30, null);
        rescuesText.rectTransform.anchorMin = rescuesText.rectTransform.anchorMax = new Vector2(1, .5f);
        rescuesText.rectTransform.pivot = new Vector2(1, .5f);
        rescuesText.rectTransform.anchoredPosition = new Vector2(-10, 0);
        rescuesText.rectTransform.sizeDelta = new Vector2(28, 40);
        var condition = Local(skin.condition);
        Details = hud.Label(root, "Fighter condition", "", condition.position, condition.size, 32,
            right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        Details.font = skin.font ? skin.font : Details.font;
        Details.color = new Color(1, .6f, .55f);
    }

    private Rect Local(Rect absolute)
    {
        float x = absolute.x - 28;
        return new Rect(right ? root.rect.width - x - absolute.width : x, -(absolute.y - 24),
            absolute.width, absolute.height);
    }

    private Image Picture(string name, string key, Rect absolute)
    {
        var rect = Local(absolute);
        return BomApprovedHudView.Sprite(root, name, skin.Get(key), new Vector2(0, 1),
            rect.position, rect.size, new Vector2(0, 1));
    }

    private Text Label(Transform parent, string name, int size, BomApprovedHudSkin.Item item)
    {
        var label = BomApprovedHudView.Text(hud, parent, name, size, skin.font);
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 26;
        label.resizeTextMaxSize = size;
        if (item != null && item.textRect.width > 0)
        {
            var safe = item.textRect;
            if (right) safe.x = item.logicalSize.x - safe.xMax;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0, 1);
            label.rectTransform.pivot = new Vector2(0, 1);
            label.rectTransform.anchoredPosition = new Vector2(safe.x, -safe.y);
            label.rectTransform.sizeDelta = safe.size;
        }
        return label;
    }

    private BomApprovedResourceBar Bar(string name, string prefix, string fill, Rect absolute, int fontSize)
    {
        var background = Picture(name + " bar", prefix + "_bg", absolute);
        return new BomApprovedResourceBar(hud, skin, background, name, prefix, fill, right, fontSize);
    }

    public void Refresh(BomBattleState.Fighter fighter, long health, long block, long maximumHp,
        bool rage = false, bool quiet = false)
    {
        hp.SetHealth(health, maximumHp, quiet);
        shield.SetVisible(!rage);
        shield.Set(Mathf.Clamp01((float)((double)block / Math.Max(1, maximumHp))), "SHIELD " + BomArenaHud.Hp(block));
        ultimateFraction = Mathf.Clamp01((float)((double)fighter.Energy / Math.Max(1, fighter.Threshold)));
        string tickets = fighter.Threshold > 0 ? fighter.Energy + "/" + fighter.Threshold : "--";
        ultimate.Set(ultimateFraction, rage ? tickets : "ULT " + tickets + "  LV " + fighter.Level);
        rescuesText.text = fighter.Rescues.ToString();
        nameText.text = (right ? ui?.right : ui?.left)?.nameText?.text ?? (right ? "FIGHTER B" : "FIGHTER A");
        var combat = right ? game.rightCombat : game.leftCombat;
        var appearance = combat ? combat.GetComponent<BattleCharacterAppearance>() : null;
        Sprite next = appearance && appearance.catalog
            ? appearance.catalog.Find(appearance.CurrentCharacterId)?.portrait : null;
        if (!next && ui && ui.comicCutIn) next = right ? ui.comicCutIn.rightPortrait : ui.comicCutIn.leftPortrait;
        portrait.sprite = next;
        ultimateTip.enabled = rage ? fighter.UltimateReady : ultimateFraction >= 1;
    }

    public void Animate(float time, float delta)
    {
        hp.Advance(delta, time);
        if (ultimateTip && ultimateTip.enabled)
            ultimateTip.color = new Color(1, 1, 1, .8f + .2f * Mathf.Sin(time * 7));
    }

    public void Dispose() { }
}
