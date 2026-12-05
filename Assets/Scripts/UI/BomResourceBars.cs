using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Two cosmetic resource bars beneath authored HP. Never writes combat values or HP geometry.</summary>
public sealed class BomResourceBars : IDisposable
{
    private readonly RectTransform shieldFill;
    private readonly RectTransform ultimateFill;
    private readonly RectTransform spark;
    private readonly BomHudGlow glow;
    private readonly Text shieldText;
    private readonly Text ultimateText;
    private readonly GameObject legacyRage;
    private readonly bool legacyRageWasActive;
    private readonly bool right;
    private readonly RectTransform root;
    private readonly RectTransform hp;
    private readonly RectTransform canvasRoot;
    private readonly Vector3[] corners = new Vector3[4];
    public float Bottom => root.anchoredPosition.y - root.sizeDelta.y;
    public float Left => root.anchoredPosition.x;
    public float Width => root.rect.width;
    public float ShieldFraction { get; private set; }
    public float UltimateFraction { get; private set; }

    public BomResourceBars(BomArenaHud hud, MemeBattleUI.FighterSlot slot, bool alignRight)
    {
        right = alignRight;
        canvasRoot = hud.Root;
        hp = slot?.hpSlider ? (RectTransform)slot.hpSlider.transform : null;
        var go = new GameObject(right ? "Fighter B resources" : "Fighter A resources", typeof(RectTransform));
        root = (RectTransform)go.transform;
        root.SetParent(hud.Root, false);
        root.anchorMin = root.anchorMax = new Vector2(.5f, .5f);
        root.pivot = new Vector2(0, 1);
        root.sizeDelta = new Vector2(480, 52);
        Relayout();
        shieldFill = Bar(hud, root, "Shield", 0, new Color(.16f, .68f, 1), out shieldText);
        ultimateFill = Bar(hud, root, "Ultimate", 27, new Color(1, .48f, .06f), out ultimateText);
        var sparkGo = new GameObject("Ultimate fuse glow", typeof(RectTransform), typeof(BomHudGlow));
        spark = (RectTransform)sparkGo.transform;
        spark.SetParent(ultimateFill.parent, false);
        spark.anchorMin = spark.anchorMax = new Vector2(0, .5f);
        spark.sizeDelta = new Vector2(42, 42);
        glow = sparkGo.GetComponent<BomHudGlow>();
        glow.raycastTarget = false;
        // Keep text readable over the glowing tip.
        ultimateText.transform.SetAsLastSibling();
        legacyRage = slot?.rageSlider ? slot.rageSlider.gameObject : null;
        if (legacyRage)
        {
            legacyRageWasActive = legacyRage.activeSelf;
            legacyRage.SetActive(false);
        }
    }

    public void Relayout()
    {
        if (!hp || !canvasRoot || !root) return;
        hp.GetWorldCorners(corners);
        var leftBottom = canvasRoot.InverseTransformPoint(corners[0]);
        var rightTop = canvasRoot.InverseTransformPoint(corners[2]);
        var position = new Vector2(leftBottom.x, leftBottom.y - 4);
        var size = new Vector2(Mathf.Max(180, rightTop.x - leftBottom.x), 52);
        if ((root.anchoredPosition - position).sqrMagnitude > .01f) root.anchoredPosition = position;
        if ((root.sizeDelta - size).sqrMagnitude > .01f) root.sizeDelta = size;
    }

    private RectTransform Bar(BomArenaHud hud, RectTransform parent, string name, float y,
        Color tint, out Text text)
    {
        var background = Image(parent, name + " bar", new Color(.018f, .035f, .06f, .96f));
        var rect = background.rectTransform;
        rect.anchorMin = new Vector2(0, 1);
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(.5f, 1);
        rect.anchoredPosition = new Vector2(0, -y);
        rect.sizeDelta = new Vector2(0, 23);
        var fill = Image(rect, name + " fill", tint).rectTransform;
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = new Vector2(2, 2);
        fill.offsetMax = new Vector2(-2, -2);
        var line = Image(fill, "Highlight", new Color(1, 1, 1, .3f)).rectTransform;
        line.anchorMin = new Vector2(0, 1);
        line.anchorMax = Vector2.one;
        line.pivot = Vector2.up;
        line.sizeDelta = new Vector2(0, 2);
        var icon = new GameObject(name + " icon", typeof(RectTransform), typeof(BomHudIcon));
        icon.transform.SetParent(rect, false);
        var graphic = icon.GetComponent<BomHudIcon>();
        graphic.SetKind(name == "Shield" ? "BLOCK" : "ULTIMATE READY");
        graphic.color = new Color(1, 1, 1, .95f);
        graphic.raycastTarget = false;
        graphic.rectTransform.anchorMin = graphic.rectTransform.anchorMax = new Vector2(right ? 1 : 0, .5f);
        graphic.rectTransform.anchoredPosition = new Vector2(right ? -13 : 13, 0);
        graphic.rectTransform.sizeDelta = new Vector2(17, 17);
        text = hud.Label(rect, name + " value", "", Vector2.zero, Vector2.zero, 16,
            TextAnchor.MiddleCenter);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(26, 0);
        text.rectTransform.offsetMax = new Vector2(-26, 0);
        text.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .8f);
        return fill;
    }

    private static Image Image(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var image = go.GetComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    public void Refresh(long block, long maxHp, long energy, long threshold, int level, bool rage = false)
    {
        // Shield has no server-provided capacity: HP maximum is the visual scale, never a gameplay cap.
        ShieldFraction = Mathf.Clamp01((float)((double)Math.Max(0, block) / Math.Max(1, maxHp)));
        UltimateFraction = Mathf.Clamp01((float)((double)Math.Max(0, energy) / Math.Max(1, threshold)));
        SetFill(shieldFill, ShieldFraction);
        shieldFill.parent.gameObject.SetActive(!rage);
        SetFill(ultimateFill, UltimateFraction);
        shieldText.text = "SHIELD " + BomArenaHud.Hp(block);
        string tickets = threshold > 0 ? energy + "/" + threshold : "--";
        ultimateText.text = rage ? tickets : "ULT " + tickets + "  LV " + level;
        spark.gameObject.SetActive(UltimateFraction > 0);
    }

    private void SetFill(RectTransform rect, float value)
    {
        rect.anchorMin = new Vector2(right ? 1 - value : 0, 0);
        rect.anchorMax = new Vector2(right ? 1 : value, 1);
        rect.offsetMin = new Vector2(2, 2);
        rect.offsetMax = new Vector2(-2, -2);
        rect.gameObject.SetActive(value > .001f);
    }

    public void Animate(float time)
    {
        if (!glow || !spark.gameObject.activeSelf) return;
        spark.anchoredPosition = new Vector2(
            (right ? 1 - UltimateFraction : UltimateFraction) * ((RectTransform)spark.parent).rect.width, 0);
        float pulse = .8f + .2f * Mathf.Sin(time * (UltimateFraction >= 1 ? 16 : 9));
        spark.localScale = Vector3.one * pulse;
        glow.color = UltimateFraction >= 1 ? new Color(1, .9f, .35f) : new Color(1, .6f, .12f);
        spark.localRotation = Quaternion.Euler(0, 0, time * 55);
    }

    public void Dispose()
    {
        if (legacyRage) legacyRage.SetActive(legacyRageWasActive);
    }
}
