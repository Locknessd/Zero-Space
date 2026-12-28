using UnityEngine;
using UnityEngine.UI;

public sealed partial class BomKoCinematic
{
    public static BomKoCinematic Create(BomArenaHud hud, RectTransform parent, Font font,
        BomCombatPresentationSettings style)
    {
        var rect = BomApprovedHudView.Rect(parent, "Authoritative K.O. cinematic", new Vector2(.5f, .5f),
            Vector2.zero, new Vector2(1920, 1080), new Vector2(.5f, .5f));
        rect.gameObject.AddComponent<Canvas>();
        var view = rect.gameObject.AddComponent<BomKoCinematic>();
        view.settings = style;
        view.group = rect.gameObject.AddComponent<CanvasGroup>();
        view.group.interactable = view.group.blocksRaycasts = false;
        view.dim = Panel(rect, "Temporary background dim", new Vector2(1920, 1080));
        view.flash = Panel(rect, "Brief final-impact flash", new Vector2(1920, 1080));
        var rays = BomApprovedHudView.Rect(rect, "Optional pooled impact rays", new Vector2(.5f, .5f),
            new Vector2(0, 60), new Vector2(980, 500), new Vector2(.5f, .5f));
        view.burst = rays.gameObject.AddComponent<BattleKoBurstGraphic>();
        view.burst.raycastTarget = false;
        view.lettering = BomApprovedHudView.Rect(rect, "K.O. typography", new Vector2(.5f, .5f),
            new Vector2(0, 60), new Vector2(760, 270), new Vector2(.5f, .5f));
        // Offset shadow, outlined letters and a thin orange rule give crisp contrast without a full-screen shader.
        view.caption = BomApprovedHudView.Text(hud, view.lettering, "K.O. letters", style.koFontSize, font);
        view.caption.fontStyle = FontStyle.BoldAndItalic;
        view.caption.resizeTextForBestFit = false;
        var outline = view.caption.GetComponent<Outline>();
        outline.effectColor = new Color(.035f, .02f, .018f, 1);
        outline.effectDistance = new Vector2(5, -5);
        var shadow = view.caption.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(.2f, .015f, .005f, .9f);
        shadow.effectDistance = new Vector2(3, -10);
        var rule = Panel(view.lettering, "Impact underline", new Vector2(390, 5));
        rule.rectTransform.anchoredPosition = new Vector2(0, -100);
        rule.color = new Color(1, .55f, .16f, .8f);
        view.winner = BomApprovedHudView.Text(hud, rect, "Authoritative winner", 34, font);
        view.winner.rectTransform.anchorMin = view.winner.rectTransform.anchorMax = new Vector2(.5f, .5f);
        view.winner.rectTransform.pivot = new Vector2(.5f, .5f);
        view.winner.rectTransform.sizeDelta = new Vector2(900, 56);
        view.winner.rectTransform.anchoredPosition = new Vector2(0, -100);
        view.caption.text = style.koCaption;
        if (font && font.dynamic)
        {
            font.RequestCharactersInTexture(style.koCaption, style.koFontSize, FontStyle.BoldAndItalic);
            font.RequestCharactersInTexture("FIGHTER AB WINS", 34, FontStyle.Bold);
        }
        view.Cancel();
        return view;
    }

    private static Image Panel(Transform parent, string name, Vector2 size)
    {
        var image = BomApprovedHudView.Sprite(parent, name, null, new Vector2(.5f, .5f),
            Vector2.zero, size, new Vector2(.5f, .5f));
        image.color = Color.clear;
        return image;
    }
}
