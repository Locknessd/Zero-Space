using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Icon/text badges below resource bars. Status lifetime comes only from the backend.</summary>
public sealed class BomStatusLabels
{
    private sealed class Badge
    {
        public Image Background;
        public Text Text;
        public BomHudIcon Icon;
        public Image SpriteIcon;
    }

    private const float Height = 30;
    private const float Gap = 6;
    private readonly List<Badge> pool = new List<Badge>();
    private readonly BomArenaHud hud;
    private readonly Text information;
    private readonly RectTransform root;
    private readonly bool right;
    private readonly BomApprovedHudSkin skin;
    private float RowHeight => skin ? 64 : Height;
    private float Spacing => skin ? 12 : Gap;
    private int used;
    private float x;
    private float y;

    public BomStatusLabels(BomArenaHud owner, Text anchor, bool alignRight,
        BomApprovedHudSkin approvedSkin = null, RectTransform designRoot = null)
    {
        hud = owner;
        information = anchor;
        right = alignRight;
        skin = approvedSkin;
        var go = new GameObject("Status labels", typeof(RectTransform));
        root = (RectTransform)go.transform;
        root.SetParent(designRoot ? designRoot : anchor.transform, false);
        root.anchorMin = root.anchorMax = skin ? new Vector2(right ? 1 : 0, 0) : new Vector2(0, 1);
        root.pivot = skin ? new Vector2(right ? 1 : 0, 0) : new Vector2(0, 1);
        if (skin)
        {
            float inset = skin.statusBottomInset;
            if (float.TryParse(Environment.GetEnvironmentVariable("BOM_HUD_BOTTOM_INSET"),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                out float configured)) inset = Mathf.Clamp(configured, 28, 300);
            root.anchoredPosition = new Vector2(right ? -28 : 28, inset);
        }
    }

    public void Refresh(JObject status, int turnNo, string recentKind, string recentCaption)
    {
        used = 0;
        x = y = 0;
        float width = skin ? 840 : Mathf.Max(1, information.rectTransform.rect.width);
        root.sizeDelta = new Vector2(width, 0);
        if (!skin) root.anchoredPosition = Vector2.down * (information.preferredHeight + Gap);
        bool alreadyListed = false;
        foreach (var active in BomEffectPresentation.Active(status, turnNo))
        {
            Add(active.kind, Name(active.kind) + " · " + active.turns +
                (skin ? "T" : active.turns == 1 ? " TURN" : " TURNS"), width);
            if (active.kind == recentKind) alreadyListed = true;
        }
        // A status removed/expired by BE must not linger as a two-second notification.
        bool layered = Array.IndexOf(BomEffectPresentation.Known, recentKind) >= 0 && recentKind != "ENERGY_DRAIN";
        if (!alreadyListed && !layered && !string.IsNullOrEmpty(recentKind))
            Add(recentKind, Name(recentKind, recentCaption), width);
        for (int i = used; i < pool.Count; i++) pool[i].Background.gameObject.SetActive(false);
        root.sizeDelta = new Vector2(width, used > 0 ? y + RowHeight : 0);
    }

    private void Add(string kind, string caption, float availableWidth)
    {
        if (used == pool.Count) pool.Add(Create());
        var badge = pool[used++];
        badge.Background.gameObject.SetActive(true);
        if (skin) badge.Text.fontSize = 28;
        badge.Text.text = caption;
        badge.Icon.SetKind(kind);
        var sprite = skin ? skin.StatusIcon(kind) : null;
        badge.Icon.gameObject.SetActive(!sprite);
        if (badge.SpriteIcon)
        {
            badge.SpriteIcon.gameObject.SetActive(sprite);
            badge.SpriteIcon.sprite = sprite;
        }
        int tone = Tone(kind);
        badge.Text.color = tone > 0 ? new Color(0.45f, 1, 0.65f) : tone < 0
            ? new Color(1, 0.42f, 0.45f) : new Color(0.87f, 0.9f, 0.94f);
        badge.Background.color = skin ? Color.white : tone > 0 ? new Color(0.025f, 0.2f, 0.09f, 0.95f) : tone < 0
            ? new Color(0.28f, 0.035f, 0.05f, 0.95f) : new Color(0.08f, 0.1f, 0.14f, 0.95f);
        if (skin) badge.Background.sprite = skin.Get(tone > 0 ? "buff_chip" : tone < 0
            ? "debuff_chip" : "neutral_chip");
        if (skin) badge.Background.type = Image.Type.Sliced;
        badge.Icon.color = badge.Text.color;
        float width = Mathf.Min(skin ? 400 : availableWidth, Mathf.Max(skin ? 200 : 80,
            badge.Text.preferredWidth + (skin ? 80 : 48)));
        if (skin && badge.Text.preferredWidth > width - 80)
            badge.Text.fontSize = Mathf.Max(24, Mathf.FloorToInt(28 * (width - 80) / badge.Text.preferredWidth));
        if (x > 0 && x + width > availableWidth)
        {
            x = 0;
            y += RowHeight + Spacing;
        }
        var rect = badge.Background.rectTransform;
        rect.anchoredPosition = new Vector2(right ? availableWidth - x - width : x, -y);
        rect.sizeDelta = new Vector2(width, RowHeight);
        x += width + Spacing;
    }

    private Badge Create()
    {
        var go = new GameObject("Status badge", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(root, false);
        var image = go.GetComponent<Image>();
        image.raycastTarget = false;
        image.rectTransform.anchorMin = image.rectTransform.anchorMax = new Vector2(0, 1);
        image.rectTransform.pivot = new Vector2(0, 1);
        var text = hud.Label(go.transform, "Status name", "", Vector2.zero, Vector2.zero, skin ? 28 : 20,
            TextAnchor.MiddleCenter);
        if (skin && skin.font) text.font = skin.font;
        text.supportRichText = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(skin ? 66 : 34, 0);
        text.rectTransform.offsetMax = new Vector2(skin ? -14 : -8, 0);
        var iconGo = new GameObject("Status icon", typeof(RectTransform), typeof(BomHudIcon));
        iconGo.transform.SetParent(go.transform, false);
        var icon = iconGo.GetComponent<BomHudIcon>();
        icon.raycastTarget = false;
        icon.rectTransform.anchorMin = icon.rectTransform.anchorMax = new Vector2(0, .5f);
        icon.rectTransform.anchoredPosition = new Vector2(17, 0);
        icon.rectTransform.sizeDelta = new Vector2(22, 22);
        Image spriteIcon = null;
        if (skin)
            spriteIcon = BomApprovedHudView.Sprite(go.transform, "Supplied status icon", null,
                new Vector2(0, .5f), new Vector2(35, 0), new Vector2(44, 44), new Vector2(.5f, .5f));
        return new Badge { Background = image, Text = text, Icon = icon, SpriteIcon = spriteIcon };
    }

    private static int Tone(string kind)
    {
        switch (kind)
        {
            case "CRIT":
            case "HEAL":
            case "BLOCK":
            case "REVIVED":
            case "ENERGY_GAIN":
            case "ULTIMATE READY": return 1;
            case "WEAKEN":
            case "VULNERABILITY":
            case "ANTI_HEAL":
            case "BURN":
            case "POISON":
            case "BLEED":
            case "ARMOR_BREAK":
            case "ARMOR_PIERCE":
            case "SHIELD_BREAK":
            case "ENERGY_DRAIN":
            case "BLIND":
            case "STUN":
            case "CRITICAL_HIT": return -1;
            default: return 0;
        }
    }

    private static string Name(string kind, string fallback = null)
    {
        switch (kind)
        {
            case "BLIND": return "BLIND";
            case "WEAKEN": return "WEAKENED";
            case "VULNERABILITY": return "VULNERABLE";
            case "ANTI_HEAL": return "HEALING REDUCED";
            case "BURN": return "BURNING";
            case "POISON": return "POISONED";
            case "BLEED": return "BLEEDING";
            case "ARMOR_BREAK": return "ARMOR BROKEN";
            case "ARMOR_PIERCE": return "ARMOR PIERCED";
            case "SHIELD_BREAK": return "SHIELD BROKEN";
            case "ENERGY_DRAIN": return "ENERGY DRAINED";
            case "ENERGY_GAIN": return "ENERGY GAINED";
            case "CRIT": return "CRIT BOOST";
            case "CRITICAL_HIT": return "CRITICAL HIT";
            case "HEAL": return "HEALED";
            case "BLOCK": return "SHIELD GAINED";
            case "REVIVED": return "REVIVED";
            case "STUN": return "STUNNED";
            case "MISS": return "MISS";
            case "ULTIMATE READY": return "ULTIMATE READY";
            default:
                if (string.IsNullOrEmpty(kind)) return "STATUS";
                foreach (char letter in kind) if (letter > 127) return "STATUS";
                return kind.Replace('_', ' ');
        }
    }
}
