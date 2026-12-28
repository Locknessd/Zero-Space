using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Fixed-capacity warm pool, updated by the existing HUD clock. Never allocates UI on a hit.</summary>
public sealed class BomDamageNumbers
{
    private sealed class Slot
    {
        public Text Label;
        public RectTransform Rect;
        public Vector2 Origin;
        public float Age = 100;
        public BomHealthBarView Owner;
        public int Lane;
    }
    private readonly Slot[] slots;
    private readonly BomCombatPresentationSettings settings;
    private readonly RectTransform root;
    private int cursor;
    public int ActiveCount { get; private set; }

    public BomDamageNumbers(BomArenaHud hud, RectTransform parent, Font font, BomCombatPresentationSettings style)
    {
        settings = style;
        root = BomApprovedHudView.Rect(parent, "Pooled HP damage numbers", new Vector2(.5f, .5f),
            Vector2.zero, new Vector2(1920, 1080), new Vector2(.5f, .5f));
        root.gameObject.AddComponent<Canvas>();
        slots = new Slot[Mathf.Clamp(style.damagePoolSize, 4, 20)];
        for (int i = 0; i < slots.Length; i++)
        {
            var label = hud.Label(root, "Damage " + i, "", Vector2.zero, new Vector2(200, 62),
                style.damageFontSize, TextAnchor.MiddleCenter);
            if (font) label.font = font;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 28;
            label.resizeTextMaxSize = style.damageFontSize;
            label.gameObject.AddComponent<Outline>().effectColor = new Color(0, 0, 0, .95f);
            label.GetComponent<Outline>().effectDistance = new Vector2(2, -2);
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            slots[i] = new Slot { Label = label, Rect = rect };
            label.gameObject.SetActive(false);
            if (i == 0 && label.font && label.font.dynamic)
                for (int size = 28; size <= style.damageFontSize; size++)
                    label.font.RequestCharactersInTexture("-0123456789,.", size, FontStyle.Bold);
        }
    }

    public static string Number(long centi) =>
        ((decimal)System.Math.Max(0, centi) / 100).ToString("#,0.##", CultureInfo.InvariantCulture);
    public static string Format(long centi) => "-" + Number(centi);

    public void Spawn(BomHealthBarView bar, long centi, bool heavy)
    {
        if (!bar || centi <= 0) return;
        int index = cursor;
        cursor = (cursor + 1) % slots.Length;
        var slot = slots[index];
        int lane = index % 6;
        foreach (var other in slots)
            if (other.Owner == bar && other.Lane == lane) other.Label.gameObject.SetActive(false);
        slot.Owner = bar;
        slot.Lane = lane;
        slot.Age = 0;
        Vector3 world = bar.Face.TransformPoint(bar.Face.rect.center);
        Vector3 point = root.InverseTransformPoint(world);
        slot.Origin = new Vector2(point.x + (lane % 3 - 1) * 190, point.y - 47 - lane / 3 * 46);
        slot.Label.text = Format(centi);
        slot.Label.color = heavy ? settings.heavyDamageColor : settings.damageColor;
        slot.Rect.localScale = Vector3.one;
        slot.Rect.anchoredPosition = slot.Origin;
        slot.Label.gameObject.SetActive(true);
        slot.Rect.SetAsLastSibling();
    }

    public void Advance(float delta)
    {
        ActiveCount = 0;
        foreach (var slot in slots)
        {
            if (!slot.Label.gameObject.activeSelf) continue;
            slot.Age += Mathf.Max(0, delta);
            float u = slot.Age / Mathf.Max(.1f, settings.damageLifetime);
            if (u >= 1) { slot.Label.gameObject.SetActive(false); continue; }
            ActiveCount++;
            slot.Rect.anchoredPosition = slot.Origin + Vector2.up * (38 * (1 - (1 - u) * (1 - u)));
            slot.Rect.localScale = Vector3.one * (1 + .22f * Mathf.Sin(Mathf.Clamp01(u * 4) * Mathf.PI));
            var color = slot.Label.color;
            color.a = Mathf.Clamp01((1 - u) * 3);
            slot.Label.color = color;
        }
    }

    public void Clear()
    {
        cursor = ActiveCount = 0;
        foreach (var slot in slots) if (slot.Label) slot.Label.gameObject.SetActive(false);
    }
}
