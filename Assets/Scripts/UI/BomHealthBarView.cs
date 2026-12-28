using UnityEngine;
using UnityEngine.UI;

/// <summary>Thin layered bar; only its own nested canvas is rebuilt while health animates.</summary>
public sealed partial class BomHealthBarView : MonoBehaviour
{
    private static readonly Unity.Profiling.ProfilerMarker AdvanceMarker = new Unity.Profiling.ProfilerMarker("BOM.HP");
    public BomCombatPresentationSettings settings;
    public BomHealthMotion Motion { get; } = new BomHealthMotion();
    public RectTransform Face { get; private set; }
    public bool FillFromRight { get; private set; }
    private Image main, trail, flash, highlight;
    private Text value;
    private bool right;
    private long lastHp = long.MinValue, lastMaximum = long.MinValue;
    private float hitAge = 100, intensity, flashHigh;

    public static BomHealthBarView Create(BomArenaHud hud, Transform parent, Vector2 position,
        Vector2 size, bool rightSide, Font font, BomCombatPresentationSettings style)
    {
        var root = BomApprovedHudView.Rect(parent, "Combat HP", new Vector2(0, 1), position, size, new Vector2(0, 1));
        root.gameObject.AddComponent<Canvas>();
        var view = root.gameObject.AddComponent<BomHealthBarView>();
        view.settings = style;
        view.right = rightSide;
        view.FillFromRight = rightSide ? style.rightFillFromRight : style.leftFillFromRight;
        view.Build(hud, root, size, font);
        return view;
    }

    private void Build(BomArenaHud hud, RectTransform root, Vector2 size, Font font)
    {
        float height = settings.barHeight;
        var face = BomApprovedHudView.Rect(root, "HP visual reaction", new Vector2(.5f, .5f),
            Vector2.zero, new Vector2(size.x, height), new Vector2(.5f, .5f));
        Face = face;
        var outer = Layer(face, "Outer frame", settings.border);
        Stretch(outer.rectTransform, 0);
        var empty = Layer(face, "Empty health", settings.empty);
        Stretch(empty.rectTransform, settings.borderWidth);
        var fillArea = BomApprovedHudView.Rect(face, "HP layers", new Vector2(.5f, .5f), Vector2.zero,
            new Vector2(size.x - settings.borderWidth * 2, height - settings.borderWidth * 2), new Vector2(.5f, .5f));
        trail = Layer(fillArea, "Delayed damage trail", settings.trail);
        main = Layer(fillArea, "Current HP", right ? settings.rightHealth : settings.leftHealth);
        flash = Layer(fillArea, "Lost HP flash", Color.clear);
        highlight = Layer(main.transform, "Upper edge highlight", new Color(1, 1, 1, .30f));
        highlight.rectTransform.anchorMin = new Vector2(0, 1);
        highlight.rectTransform.anchorMax = Vector2.one;
        highlight.rectTransform.pivot = new Vector2(.5f, 1);
        highlight.rectTransform.offsetMin = new Vector2(0, -2);
        highlight.rectTransform.offsetMax = Vector2.zero;
        if (settings.segments)
            for (int i = 1; i < 4; i++)
            {
                var segment = Layer(fillArea, "Quarter divider", new Color(0, 0, 0, .15f));
                segment.rectTransform.anchorMin = segment.rectTransform.anchorMax = new Vector2(i / 4f, .5f);
                segment.rectTransform.sizeDelta = new Vector2(1, height - 4);
            }
        value = BomApprovedHudView.Text(hud, root, "Authoritative HP value", 32, font);
        value.resizeTextForBestFit = false;
        value.text = "--";
        value.GetComponent<Outline>().effectDistance = new Vector2(1.5f, -1.5f);
        if (value.font && value.font.dynamic)
            value.font.RequestCharactersInTexture("0123456789, /-", 32, FontStyle.Bold);
        Render(0);
    }

    private static Image Layer(Transform parent, string name, Color color)
    {
        var rect = BomApprovedHudView.Rect(parent, name, new Vector2(.5f, .5f), Vector2.zero,
            Vector2.zero, new Vector2(.5f, .5f));
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        image.color = color;
        return image;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = -Vector2.one * inset;
    }

    public void SetHealth(long hp, long maximum, bool immediate)
    {
        Motion.Set(hp, maximum, immediate);
        if (immediate) hitAge = 100;
        if (lastHp != Motion.Health || lastMaximum != Motion.Maximum)
        {
            lastHp = Motion.Health;
            lastMaximum = Motion.Maximum;
            value.text = maximum > 0 ? BomDamageNumbers.Number(lastHp) + " / " +
                BomDamageNumbers.Number(lastMaximum) : "--";
        }
        if (immediate) Render(0);
    }

    public void Impact(long hpLoss, bool heavy)
    {
        if (hpLoss <= 0 || Motion.Maximum <= 0) return;
        float severity = Mathf.Clamp01((float)((double)hpLoss / Motion.Maximum) /
            Mathf.Max(.001f, settings.heavyLossFraction));
        intensity = heavy ? 1 : Mathf.Lerp(.35f, .8f, severity);
        flashHigh = Mathf.Max(Motion.Trail, Motion.Main);
        hitAge = 0;
    }

    public void Advance(float unscaledDelta, float now)
    {
        using var sample = AdvanceMarker.Auto();
        Motion.Advance(unscaledDelta, settings);
        hitAge += Mathf.Max(0, unscaledDelta);
        Render(now);
    }

    private void Render(float now)
    {
        Range(main.rectTransform, 0, Motion.Main);
        Range(trail.rectTransform, 0, Motion.Trail);
        Range(flash.rectTransform, Motion.Target, Mathf.Max(Motion.Target, flashHigh));
        float flashAlpha = 1 - Mathf.Clamp01(hitAge / Mathf.Max(.001f, settings.flashSeconds));
        flash.color = new Color(1, 1, 1, flashAlpha * settings.flashIntensity);
        Color tint = right ? settings.rightHealth : settings.leftHealth;
        if (Motion.Target <= settings.dangerThreshold) tint = settings.danger;
        else if (Motion.Target <= settings.amberThreshold) tint = settings.amber;
        if (Motion.Target > 0 && Motion.Target <= settings.criticalThreshold)
            tint = Color.Lerp(tint, Color.white, (.5f + .5f * Mathf.Sin(now * 5)) * settings.criticalPulse);
        main.color = tint;
        float u = Mathf.Clamp01(hitAge / Mathf.Max(.001f, settings.punchSeconds));
        float punch = Mathf.Sin(u * Mathf.PI) * (1 - u) * 1.6f;
        var scale = new Vector3(1, 1 + (settings.punchScale - 1) * intensity * punch, 1);
        if (Face.localScale != scale) Face.localScale = scale;
        float shake = 1 - Mathf.Clamp01(hitAge / Mathf.Max(.001f, settings.shakeSeconds));
        float pixels = Mathf.Lerp(settings.lightShake, settings.heavyShake, intensity);
        var position = new Vector2(Mathf.Sin(hitAge * 125) * pixels * shake * shake,
            Mathf.Sin(hitAge * 87) * pixels * .25f * shake * shake);
        if (Face.anchoredPosition != position) Face.anchoredPosition = position;
    }

    private void Range(RectTransform rect, float low, float high)
    {
        low = Mathf.Clamp01(low);
        high = Mathf.Clamp(high, low, 1);
        var min = new Vector2(FillFromRight ? 1 - high : low, 0);
        var max = new Vector2(FillFromRight ? 1 - low : high, 1);
        if (rect.anchorMin != min) rect.anchorMin = min;
        if (rect.anchorMax != max) rect.anchorMax = max;
        if (rect.offsetMin != Vector2.zero) rect.offsetMin = Vector2.zero;
        if (rect.offsetMax != Vector2.zero) rect.offsetMax = Vector2.zero;
    }
}
