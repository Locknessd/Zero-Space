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
        public float Started;
    }
    private readonly List<Badge> badges = new List<Badge>();
    private GameManager game;
    private BomArenaHud hud;

    public void Initialize(GameManager manager)
    {
        game = manager;
        hud = GetComponent<BomArenaHud>();
    }

    public void BeginAction(JObject action)
    {
        if (action.Value<long?>("shieldBroken") > 0) Show(action.Value<string>("target"), "SHIELD_BREAK");
        if (action.Value<int?>("weakenedPct") > 0) Show(action.Value<string>("actor"), "WEAKEN");
        if (action["modifiers"]?.Value<long?>("weakenPpm") > 0) Show(action.Value<string>("actor"), "WEAKEN");
        if (action["modifiers"]?.Value<long?>("vulnerabilityPpm") > 0)
            Show(action.Value<string>("target"), "VULNERABILITY");
    }

    public void Contact(JObject action, JObject hit)
    {
        string target = action.Value<string>("target");
        if (hit.Value<bool?>("miss") == true)
        {
            Show(target, "MISS");
            return;
        }
        Show(target, "-" + BomArenaHud.Hp(hit.Value<long?>("damage") ?? 0));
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
        // Bound the number of concurrent damage labels.
        if (badges.Count >= 12) Remove(0);
        var label = hud.Label(hud.Root, "Effect " + effect, Caption(effect), Vector2.zero,
            new Vector2(420, 62), 33, TextAnchor.MiddleCenter, Color.white);
        label.gameObject.AddComponent<Outline>().effectColor = Color.black;
        badges.Add(new Badge { Side = side, Label = label, Started = Time.unscaledTime });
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
        var camera = Camera.main;
        if (!camera || !hud || !hud.Root) return;
        for (int i = badges.Count - 1; i >= 0; i--)
        {
            var badge = badges[i];
            float age = Time.unscaledTime - badge.Started;
            if (age >= 1.6f) { Remove(i); continue; }
            var fighter = badge.Side == "A" ? game.leftCombat : game.rightCombat;
            if (!fighter) continue;
            Vector3 screen = camera.WorldToScreenPoint(fighter.transform.position + Vector3.up * 2.1f);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud.Root, screen, null, out var point);
            var rect = badge.Label.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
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
        if (badges[index].Label) Destroy(badges[index].Label.gameObject);
        badges.RemoveAt(index);
    }

    private void OnDestroy() => Clear();
}
