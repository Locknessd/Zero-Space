using UnityEngine;
using UnityEngine.UI;

/// <summary>Clips the declared fill region; the full source sprite remains at its authored size.</summary>
public sealed class BomApprovedResourceBar
{
    private readonly RectTransform crop;
    private readonly RectTransform pixels;
    private readonly Rect region;
    private readonly bool right;
    private readonly Text label;
    private readonly GameObject root;

    public BomApprovedResourceBar(BomArenaHud hud, BomApprovedHudSkin skin, Image background,
        string name, string prefix, string fillKey, bool alignRight, int fontSize)
    {
        root = background.gameObject;
        right = alignRight;
        var item = skin.ItemFor(fillKey);
        region = item.fillRect.width > 0 ? item.fillRect : new Rect(Vector2.zero, item.logicalSize);
        crop = BomApprovedHudView.Rect(background.transform, name + " crop", new Vector2(0, 1),
            new Vector2(region.x, -region.y), region.size, new Vector2(0, 1));
        crop.gameObject.AddComponent<RectMask2D>();
        var fill = BomApprovedHudView.Sprite(crop, name + " fill", item.sprite, new Vector2(0, 1),
            new Vector2(-region.x, region.y), item.logicalSize, new Vector2(0, 1));
        fill.type = Image.Type.Simple;
        pixels = fill.rectTransform;
        BomApprovedHudView.Sprite(background.transform, name + " frame", skin.Get(prefix + "_frame_" +
            (right ? "right" : "left")), new Vector2(.5f, .5f), Vector2.zero,
            item.logicalSize, new Vector2(.5f, .5f));
        label = BomApprovedHudView.Text(hud, background.transform, name + " value", fontSize, skin.font);
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 26;
        label.resizeTextMaxSize = fontSize;
        var safe = skin.ItemFor(prefix + "_bg").textRect;
        if (safe.width <= 0) safe = region;
        label.rectTransform.anchorMin = label.rectTransform.anchorMax = new Vector2(0, 1);
        label.rectTransform.pivot = new Vector2(0, 1);
        label.rectTransform.anchoredPosition = new Vector2(safe.x, -safe.y);
        label.rectTransform.sizeDelta = safe.size;
    }

    public void SetVisible(bool visible) => root.SetActive(visible);

    public void Set(float fraction, string text)
    {
        float width = region.width * Mathf.Clamp01(fraction);
        float offset = right ? region.width - width : 0;
        crop.sizeDelta = new Vector2(width, region.height);
        crop.anchoredPosition = new Vector2(region.x + offset, -region.y);
        pixels.anchoredPosition = new Vector2(-region.x - offset, region.y);
        label.text = text;
    }
}
