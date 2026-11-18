using UnityEngine;
using UnityEngine.UI;

public sealed partial class BomArenaHud
{
    public void Reflow()
    {
        if (!Root) return;
        if (approved != null)
        {
            approved.Reflow();
            return;
        }
        for (int i = 0; i < resources.Length; i++)
        {
            var bars = resources[i];
            if (bars == null) continue;
            bars.Relayout();
            bars.Animate(Time.unscaledTime);
            if (!information[i]) continue;
            var rect = information[i].rectTransform;
            var position = new Vector2(bars.Left, bars.Bottom - 6);
            var size = new Vector2(Mathf.Max(180, bars.Width), 125);
            if ((rect.anchoredPosition - position).sqrMagnitude > .01f) rect.anchoredPosition = position;
            if ((rect.sizeDelta - size).sqrMagnitude > .01f)
            {
                rect.sizeDelta = size;
                var fighter = state.Side(i == 0 ? "A" : "B");
                statusLabels[i]?.Refresh(fighter.Status, state.TurnNo,
                    recentUntil[i] > Time.unscaledTime ? recentKind[i] : null, recentMessage[i]);
            }
        }
    }

    private void SizeRendererLabels()
    {
        if (!ui || !Root || Root.rect.height <= 0) return;
        float units = Root.rect.height / 1080f;
        foreach (var slot in new[] { ui.left, ui.right })
        {
            if (slot == null) continue;
            SizeLabel(slot.nameText, Mathf.CeilToInt(52 * units));
            SizeLabel(slot.healthText, Mathf.CeilToInt(40 * units));
        }
    }

    private static void SizeLabel(Text label, int size)
    {
        if (!label) return;
        label.fontSize = Mathf.Max(label.fontSize, size);
        label.resizeTextForBestFit = false;
        label.verticalOverflow = VerticalWrapMode.Overflow;
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
    }
}
