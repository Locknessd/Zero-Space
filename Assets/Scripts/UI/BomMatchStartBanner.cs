using UnityEngine;
using UnityEngine.UI;

/// <summary>One nonblocking READY/FIGHT presentation per new live match, captured with the Unity HUD.</summary>
public sealed class BomMatchStartBanner : MonoBehaviour
{
    public const float ReadySeconds = .65f;
    public const float FightSeconds = .75f;
    private RectTransform panel;
    private CanvasGroup group;
    private Text caption;
    private Image leftAccent, rightAccent;
    private float startedAt;
    private string observedMatch;
    private bool showingFight;
    public bool IsVisible => group && gameObject.activeSelf;
    public string Caption => caption ? caption.text : "";

    public static BomMatchStartBanner Create(BomArenaHud hud, Transform parent, Font font)
    {
        var rect = BomApprovedHudView.Rect(parent, "Match READY FIGHT", new Vector2(.5f, .5f),
            new Vector2(0, 65), new Vector2(940, 210), new Vector2(.5f, .5f));
        var banner = rect.gameObject.AddComponent<BomMatchStartBanner>();
        banner.panel = rect;
        banner.group = rect.gameObject.AddComponent<CanvasGroup>();
        banner.group.interactable = false;
        banner.group.blocksRaycasts = false;
        banner.leftAccent = Accent(rect, -340);
        banner.rightAccent = Accent(rect, 340);
        banner.caption = BomApprovedHudView.Text(hud, rect, "READY FIGHT caption", 144, font);
        banner.caption.fontStyle = FontStyle.BoldAndItalic;
        banner.caption.resizeTextForBestFit = false;
        banner.caption.raycastTarget = false;
        banner.caption.color = Color.white;
        var outline = banner.caption.GetComponent<Outline>();
        outline.effectColor = new Color(.025f, .035f, .055f, .95f);
        outline.effectDistance = new Vector2(3, -3);
        banner.Cancel();
        return banner;
    }

    private static Image Accent(Transform parent, float x)
    {
        var rect = BomApprovedHudView.Rect(parent, "Start accent", new Vector2(.5f, .5f),
            new Vector2(x, -7), new Vector2(95, 7), new Vector2(.5f, .5f));
        rect.localRotation = Quaternion.Euler(0, 0, -9);
        var image = rect.gameObject.AddComponent<Image>();
        image.raycastTarget = false;
        return image;
    }

    public bool ObserveMatch(string matchId, bool animate)
    {
        if (string.IsNullOrEmpty(matchId))
        {
            Cancel();
            return false;
        }
        if (matchId == observedMatch) return false;
        observedMatch = matchId;
        Cancel();
        if (!animate) return false;
        startedAt = Time.unscaledTime;
        showingFight = false;
        caption.text = "READY";
        caption.color = new Color(.6f, .94f, 1);
        gameObject.SetActive(true);
        Render(0);
        return true;
    }

    public void Cancel()
    {
        if (group) group.alpha = 0;
        gameObject.SetActive(false);
    }

    private void Update() => Render(Time.unscaledTime - startedAt);

    private void Render(float elapsed)
    {
        if (!float.IsFinite(elapsed) || elapsed < 0 || elapsed >= ReadySeconds + FightSeconds)
        {
            Cancel();
            return;
        }
        bool fight = elapsed >= ReadySeconds;
        if (fight != showingFight)
        {
            showingFight = fight;
            caption.text = fight ? "FIGHT!" : "READY";
            caption.color = fight ? new Color(1, .8f, .18f) : new Color(.6f, .94f, 1);
        }
        float age = fight ? elapsed - ReadySeconds : elapsed;
        float duration = fight ? FightSeconds : ReadySeconds;
        group.alpha = Mathf.Min(Mathf.Clamp01(age / .08f), Mathf.Clamp01((duration - age) / .13f));
        float pop = age < .12f ? Mathf.Lerp(.72f, 1.08f, Mathf.SmoothStep(0, 1, age / .12f))
            : Mathf.Lerp(1.08f, 1, Mathf.SmoothStep(0, 1, (age - .12f) / .18f));
        panel.localScale = Vector3.one * pop;
        leftAccent.color = rightAccent.color = caption.color;
    }
}
