using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Server-authorized, unscaled UI timeline. No animation, time scale, camera or signal ownership.</summary>
public sealed partial class BomKoCinematic : MonoBehaviour
{
    private static readonly Unity.Profiling.ProfilerMarker AdvanceMarker = new Unity.Profiling.ProfilerMarker("BOM.KO");
    public BomCombatPresentationSettings settings;
    public bool IsVisible { get; private set; }
    public int ShowCount { get; private set; }
    public event Action Completed;
    private CanvasGroup group;
    private RectTransform lettering;
    private Text caption, winner;
    private Image dim, flash;
    private BattleKoBurstGraphic burst;
    private BattleSfxPlayer sfx;
    private float age;
    private bool whooshPlayed;
    public float TotalSeconds => settings.impactSeconds + settings.entranceSeconds +
        settings.holdSeconds + settings.exitSeconds;

    public void Play(string winnerCaption, BattleSfxPlayer sounds)
    {
        Cancel();
        sfx = sounds;
        winner.text = winnerCaption;
        caption.text = settings.koCaption;
        age = 0;
        whooshPlayed = false;
        IsVisible = true;
        ShowCount++;
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        if (Application.isPlaying && sfx) sfx.PlayCinematicKnockout(settings.soundVolume);
        RenderAt(0);
    }

    public void Advance(float unscaledDelta)
    {
        if (!IsVisible) return;
        using var sample = AdvanceMarker.Auto();
        age += Mathf.Max(0, unscaledDelta);
        if (!whooshPlayed && age >= settings.impactSeconds)
        {
            whooshPlayed = true;
            if (Application.isPlaying && sfx) sfx.PlayKoEntrance(settings.soundVolume);
        }
        RenderAt(age);
        if (age < TotalSeconds) return;
        Cancel();
        Completed?.Invoke();
    }

    public void RenderAt(float seconds)
    {
        float enterAt = settings.impactSeconds;
        float holdAt = enterAt + settings.entranceSeconds;
        float exitAt = holdAt + settings.holdSeconds;
        float exit = Mathf.Clamp01((seconds - exitAt) / Mathf.Max(.01f, settings.exitSeconds));
        float entrance = Mathf.Clamp01((seconds - enterAt) / Mathf.Max(.01f, settings.entranceSeconds));
        float scale;
        if (entrance < .55f)
        {
            float u = entrance / .55f;
            scale = Mathf.Lerp(settings.initialScale, settings.impactScale, 1 - Mathf.Pow(1 - u, 3));
        }
        else if (entrance < .78f)
            scale = Mathf.Lerp(settings.impactScale, settings.overshootScale, (entrance - .55f) / .23f);
        else scale = Mathf.Lerp(settings.overshootScale, 1, (entrance - .78f) / .22f);
        var letterScale = Vector3.one * scale * (1 + exit * .12f);
        if (lettering.localScale != letterScale) lettering.localScale = letterScale;
        float shake = settings.cinematicFx ? settings.koShake * Mathf.Clamp01(1 - seconds / .28f) : 0;
        var letterPosition = new Vector2(Mathf.Sin(seconds * 125) * shake,
            60 + Mathf.Sin(seconds * 91) * shake * .5f + exit * 22);
        if (lettering.anchoredPosition != letterPosition) lettering.anchoredPosition = letterPosition;
        group.alpha = 1 - exit * exit;
        caption.color = WithAlpha(settings.koColor, seconds < enterAt ? 0 : Mathf.Clamp01(entrance * 10));
        winner.color = WithAlpha(new Color(1, .94f, .8f), Mathf.Clamp01((seconds - holdAt) / .16f));
        dim.color = new Color(.02f, .025f, .035f, settings.cinematicFx ?
            settings.backgroundDim * Mathf.Clamp01(seconds / .12f) : 0);
        float flashAlpha = settings.cinematicFx ? settings.koFlash *
            Mathf.Clamp01(1 - seconds / Mathf.Max(.01f, settings.impactSeconds)) : 0;
        flash.color = new Color(1, .94f, .78f, flashAlpha);
        burst.color = new Color(1, 1, 1, settings.cinematicFx ? settings.burstIntensity : 0);
        float burstProgress = Mathf.Clamp01((seconds - enterAt) / .4f);
        if (seconds < enterAt || !settings.cinematicFx) burstProgress = 1;
        if (!Mathf.Approximately(burst.Progress, burstProgress)) burst.Progress = burstProgress;
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a = alpha;
        return color;
    }

    public void Cancel()
    {
        IsVisible = false;
        sfx = null;
        if (group) group.alpha = 0;
        if (lettering)
        {
            lettering.localScale = Vector3.one;
            lettering.anchoredPosition = new Vector2(0, 60);
        }
        if (dim) dim.color = Color.clear;
        if (flash) flash.color = Color.clear;
        gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        IsVisible = false;
        if (group) group.alpha = 0;
    }
}
