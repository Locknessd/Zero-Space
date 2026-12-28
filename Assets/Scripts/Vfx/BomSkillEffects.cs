using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Damage popups, HUD notifications and a restartable heal effect. No combat decisions.</summary>
public sealed class BomSkillEffects : MonoBehaviour
{
    private sealed class Badge
    {
        public string Side;
        public Text Label;
        public RectTransform Rect;
        public float Started;
    }
    private const int MaximumBadges = 12;
    private readonly List<Badge> badges = new List<Badge>(MaximumBadges);
    private readonly List<Badge> pool = new List<Badge>(MaximumBadges);
    private GameManager game;
    private BomArenaHud hud;
    private Camera cameraSource;
    private RectTransform damageLayer;
    public int PooledBadgeCount => pool.Count;
    public int ActiveBadgeCount => badges.Count;

    public void Initialize(GameManager manager)
    {
        game = manager;
        hud = GetComponent<BomArenaHud>();
        if (!game.Duel) Prewarm();
    }

    private void Prewarm()
    {
        if (!hud || !hud.Root) return;
        if (!damageLayer)
        {
            var layer = new GameObject("Damage popup canvas", typeof(RectTransform), typeof(Canvas));
            damageLayer = (RectTransform)layer.transform;
            damageLayer.SetParent(hud.Root, false);
            damageLayer.anchorMin = Vector2.zero;
            damageLayer.anchorMax = Vector2.one;
            damageLayer.pivot = hud.Root.pivot;
            damageLayer.offsetMin = damageLayer.offsetMax = Vector2.zero;
            var parentCanvas = hud.Root.GetComponentInParent<Canvas>();
            if (parentCanvas)
                layer.GetComponent<Canvas>().additionalShaderChannels = parentCanvas.additionalShaderChannels;
            // Keep the authored HUD out of batch rebuilds caused by floating text transforms.
            // Nested canvas inherits the parent's render/sorting space; no extra camera/raycaster.
        }
        while (pool.Count < MaximumBadges)
        {
            var label = hud.Label(damageLayer, "Damage popup", "", Vector2.zero,
                new Vector2(420, 62), 33, TextAnchor.MiddleCenter, Color.white);
            label.gameObject.AddComponent<Outline>().effectColor = Color.black;
            label.raycastTarget = false;
            var rect = label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            label.gameObject.SetActive(false);
            if (pool.Count == 0 && label.font && label.font.dynamic)
                label.font.RequestCharactersInTexture("-0123456789,", label.fontSize, label.fontStyle);
            pool.Add(new Badge { Label = label, Rect = rect });
        }
    }

    public void BeginAction(JObject action)
    {
        if (action.Value<long?>("shieldBroken") > 0) Show(action.Value<string>("target"), "SHIELD_BREAK");
        if (action.Value<int?>("weakenedPct") > 0) Show(action.Value<string>("actor"), "WEAKEN");
        if (action["modifiers"]?.Value<long?>("weakenPpm") > 0) Show(action.Value<string>("actor"), "WEAKEN");
        if (action["modifiers"]?.Value<long?>("vulnerabilityPpm") > 0)
            Show(action.Value<string>("target"), "VULNERABILITY");
    }

    public void Contact(JObject action, JObject hit, bool allowSkillEffects = true)
    {
        string target = action.Value<string>("target");
        if (hit.Value<bool?>("miss") == true)
        {
            Show(target, "MISS");
            return;
        }
        if (!hud || !hud.UsesCombatHealth)
            Show(target, "-" + BomArenaHud.Hp(hit.Value<long?>("damage") ?? 0));
        if (!allowSkillEffects) return;
        if (action["modifiers"]?.Value<bool?>("crit") == true) Show(target, "CRITICAL_HIT");
        if (action["modifiers"]?.Value<long?>("armorBreakPpm") > 0) Show(target, "ARMOR_BREAK");
        if (action["effect"] is JObject effect && effect.Value<bool?>("procced") == true)
        {
            string kind = effect.Value<string>("kind");
            if (kind == "ARMOR_PIERCE" || kind == "SHIELD_BREAK") Show(target, kind);
        }
    }

    public void Show(string side, string effect, bool playHealing = false)
    {
        if (side != "A" && side != "B" || !hud || !hud.Root || string.IsNullOrEmpty(effect)) return;
        if (effect.Length > 32) return;
        if (effect[0] != '-')
        {
            hud.ShowStatus(side, effect, Caption(effect));
            if (playHealing) hud.PlayHealing(side);
            return;
        }
        if (game && game.Duel) return;
        if (badges.Count >= MaximumBadges) Remove(0);
        Badge badge = null;
        foreach (var candidate in pool)
            if (candidate.Label && !candidate.Label.gameObject.activeSelf) { badge = candidate; break; }
        if (badge == null) return;
        badge.Side = side;
        badge.Started = Time.unscaledTime;
        badge.Label.text = Caption(effect);
        badge.Label.color = Color.white;
        badge.Rect.localScale = Vector3.one;
        damageLayer.SetAsLastSibling();
        badge.Rect.SetAsLastSibling();
        badge.Label.gameObject.SetActive(true);
        badges.Add(badge);
    }

    private static string Caption(string effect)
    {
        switch (effect)
        {
            case "CRITICAL_HIT": return "CRITICAL!";
            default: return effect.Replace('_', ' ');
        }
    }

    private void LateUpdate()
    {
        if (!cameraSource) cameraSource = Camera.main;
        if (!cameraSource || !game || !hud || !hud.Root) return;
        for (int i = badges.Count - 1; i >= 0; i--)
        {
            var badge = badges[i];
            float age = Time.unscaledTime - badge.Started;
            if (age >= 1.6f) { Remove(i); continue; }
            var fighter = badge.Side == "A" ? game.leftCombat : game.rightCombat;
            if (!fighter) continue;
            Vector3 screen = cameraSource.WorldToScreenPoint(fighter.transform.position + Vector3.up * 2.1f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud.Root, screen, null, out var point);
            var rect = badge.Rect;
            rect.anchoredPosition = point + Vector2.up * (age * 42 + i % 3 * 38);
            rect.localScale = Vector3.one * (1 + .1f * Mathf.Sin(age * 15));
            var color = badge.Label.color;
            color.a = Mathf.Clamp01((1.6f - age) * 3);
            badge.Label.color = color;
        }
    }

    public void Clear()
    {
        while (badges.Count > 0) Remove(0);
        if (hud) hud.ClearEffects();
    }

    private void Remove(int index)
    {
        if (badges[index].Label) badges[index].Label.gameObject.SetActive(false);
        badges.RemoveAt(index);
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        if (damageLayer)
        {
            if (Application.isPlaying) Destroy(damageLayer.gameObject);
            else DestroyImmediate(damageLayer.gameObject);
        }
        badges.Clear();
        pool.Clear();
    }
}
