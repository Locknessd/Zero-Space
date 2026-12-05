using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class DuelFighterHud : MonoBehaviour
{
    public bool right;
    public RectTransform motion;
    public RectTransform picture;
    public Image portrait;
    public Image rim;
    public Image portraitLight;
    public DuelGauge health;
    public DuelGauge charge;
    public TMP_Text fighterName;
    public TMP_Text hpValue;
    public TMP_Text energyValue;
    public TMP_Text powerValue;
    public TMP_Text powerLabel;
    public TMP_Text condition;
    public TMP_Text guard;
    public Image defensePlate;
    public Image statusPlate;
    public TMP_Text rank;
    public TMP_Text[] popups;
    public Color accent;
    public Color IdentityAccent { get; set; }
    bool quietHealth, quietEnergy;
    public bool TookDamage { get; private set; }
    public bool Ready { get; private set; }
    public long Health { get; private set; }
    public long Maximum { get; private set; }
    public bool HasHealth { get; private set; }
    public float Fraction => HasHealth && Maximum > 0 ? (float)((double)Health / Maximum) : 0;

    static readonly Color Ivory = new Color(1f, .94f, .78f);
    static readonly Color Danger = new Color(1f, .25f, .22f);
    static readonly Color Recovery = new Color(.58f, 1f, .72f);
    static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    float trail;
    float impact;
    float mend;
    float entrance;
    float gain;
    float energy;
    float energyAim;
    float readyAt;
    float released;
    float powerAt;
    float lastTick = -100;
    double? lastEnergy;
    double lastCapacity;
    int lastLevel;
    string result;
    string fighterCondition;
    long lastBlock = -1;
    int lastRescues = -1;
    bool lastShowBlock = true;
    int nextPopup;
    readonly float[] born = new float[3];

    public void ResetCard()
    {
        HasHealth = false;
        quietHealth = quietEnergy = true;
        TookDamage = false;
        lastEnergy = null;
        lastBlock = -1;
        lastRescues = -1;
        Ready = false;
        result = fighterCondition = "";
        impact = mend = gain = released = powerAt = readyAt = -100;
        energyAim = energy = trail = 0;
        health.Set(-1, 0, 0);
        charge.Set(-1, 0, 0);
        hpValue.text = energyValue.text = powerValue.text = "—";
        powerLabel.text = "ULT DMG";
        rank.text = "ULT";
        guard.text = condition.text = "";
        defensePlate.enabled = statusPlate.enabled = false;
        entrance = Time.unscaledTime;
        for (int i = 0; i < popups.Length; i++)
        {
            born[i] = -100;
            popups[i].gameObject.SetActive(false);
        }
    }

    public void Identity(string title, Sprite sprite)
    {
        string upper = title.ToUpperInvariant();
        if (fighterName.text == upper && portrait.sprite == sprite) return;
        fighterName.text = upper;
        fighterName.color = Color.Lerp(Ivory, IdentityAccent, .26f);
        portrait.sprite = sprite;
        portrait.enabled = sprite;
        entrance = Time.unscaledTime;
    }

    public static string Number(long value, bool centi)
    {
        return centi ? ((decimal)value / 100).ToString("#,0.##", Invariant) : value.ToString("N0", Invariant);
    }

    public void ApplyNextStateQuietly() => quietHealth = quietEnergy = true;

    public void SetHealth(long value, long maximum, bool centi, bool quiet)
    {
        if (maximum <= 0) return;
        quiet |= quietHealth;
        quietHealth = false;
        if (HasHealth && Health == value && Maximum == maximum) return;
        float before = Fraction;
        long previous = Health;
        bool changed = HasHealth && previous != value && !quiet;
        Health = value;
        Maximum = maximum;
        HasHealth = true;
        hpValue.text = Number(value, centi) + " / " + Number(maximum, centi);
        if (changed && value < previous)
        {
            TookDamage = true;
            impact = Time.unscaledTime;
            mend = -100;
            trail = Mathf.Max(before, trail);
            Popup("−" + Number(previous - value, centi), Danger);
        }
        else if (changed)
        {
            mend = Time.unscaledTime;
            impact = -100;
            trail = before;
            Popup("+" + Number(value - previous, centi), Recovery);
        }
        else trail = Fraction;
        health.Set(Fraction, trail, changed && value < previous ? 1 : 0);
        Status();
    }

    public void SetEnergy(double current, double capacity, int level, bool quiet)
    {
        quiet |= quietEnergy;
        quietEnergy = false;
        if (current == lastEnergy && capacity == lastCapacity && level == lastLevel) return;
        float now = Time.unscaledTime;
        bool known = lastEnergy.HasValue;
        bool increased = known && current > lastEnergy.Value;
        energyAim = capacity > 0 ? Mathf.Clamp01((float)((double)current / capacity)) : 0;
        if (!known || quiet || energyAim < energy) energy = energyAim;
        if (increased && !quiet) gain = now;
        bool full = capacity > 0 && current >= capacity;
        if (full && !Ready && !quiet) readyAt = now;
        Ready = full;
        energyValue.text = capacity > 0 ? current.ToString("#,0.##", Invariant) + " / " + capacity.ToString("#,0.##", Invariant) : "—";
        rank.text = level > 0 ? "ULT  " + level.ToString("00") : "ULT";
        lastEnergy = current;
        lastCapacity = capacity;
        lastLevel = level;
        Status();
    }

    public void SetDefense(long block, int rescues, string activeCondition, bool showBlock = true)
    {
        if (lastBlock != block || lastRescues != rescues || lastShowBlock != showBlock)
        {
            defensePlate.enabled = true;
            guard.text = (showBlock ? "SHIELD  " + Number(block, true) + "     " : "") + "RESCUES  " + rescues;
            lastShowBlock = showBlock;
            lastBlock = block;
            lastRescues = rescues;
        }
        if (fighterCondition == activeCondition) return;
        fighterCondition = activeCondition;
        Status();
    }

    public void Activate(long hpLoss)
    {
        powerLabel.text = "LAST ULT DMG";
        powerValue.text = Number(hpLoss, true);
        powerAt = released = Time.unscaledTime;
        Status();
    }

    public void Finish(bool won, bool perfect)
    {
        result = won ? (perfect ? "PERFECT  /  VICTORY" : "VICTORY") : "DEFEAT";
        readyAt = Time.unscaledTime;
        Status();
    }

    void Status()
    {
        string next = !string.IsNullOrEmpty(result) ? result :
            !string.IsNullOrEmpty(fighterCondition) ? fighterCondition :
            Time.unscaledTime - released < 1.2f ? "ULTIMATE ACTIVE" :
            Ready ? "ULTIMATE READY" : HasHealth && Fraction <= .23f ? "CRITICAL" : "";
        if (condition.text != next) condition.text = next;
        statusPlate.enabled = next.Length > 0;
        condition.color = next == "CRITICAL" || next == "DEFEAT" ? Danger : Ivory;
    }

    void Popup(string text, Color tint)
    {
        int i = nextPopup++ % popups.Length;
        born[i] = Time.unscaledTime;
        popups[i].text = text;
        popups[i].color = tint;
        popups[i].gameObject.SetActive(true);
    }

    public void Animate(float now, float dt)
    {
        float hit = Mathf.Clamp01(1 - (now - impact) / .29f);
        float heal = Mathf.Clamp01(1 - (now - mend) / .65f);
        float surge = Mathf.Clamp01(1 - (now - gain) / .56f);
        float intro = Mathf.Pow(Mathf.Clamp01(1 - (now - entrance) / .55f), 3);
        float burst = Mathf.Clamp01(1 - (now - readyAt) / .70f);
        float low = HasHealth && Fraction <= .23f && string.IsNullOrEmpty(result)
            ? .48f + .32f * Mathf.Sin(now * 6) : 0;
        if (now - impact > .24f) trail = Mathf.MoveTowards(trail, Fraction, dt * 1.55f);
        energy = Mathf.MoveTowards(energy, energyAim, dt * 2.4f);
        health.Set(HasHealth ? Fraction : -1, trail, hit - heal);
        charge.Set(lastEnergy.HasValue ? energy : -1, energy, Mathf.Max(surge, burst));
        float side = right ? 1 : -1;
        motion.anchoredPosition = new Vector2(side * (intro * 68 + hit * hit * Mathf.Sin(now * 90) * 6), 0);
        picture.localScale = Vector3.one * (1 + intro * .17f + hit * .035f);
        rim.color = Color.Lerp(Color.white, Danger, Mathf.Max(hit, low));
        float emphasis = Mathf.Max(Mathf.Max(hit, low), burst);
        bool victory = !string.IsNullOrEmpty(result) && result != "DEFEAT";
        Color resting = victory ? Ivory : IdentityAccent;
        var light = Color.Lerp(resting, hit > 0 || low > 0 ? Danger : Ivory, emphasis);
        light.a = (victory ? .30f : .08f) + .06f * Mathf.Sin(now * 2.8f) + Mathf.Max(emphasis, heal) * .65f;
        portraitLight.color = light;
        powerValue.rectTransform.localScale = Vector3.one * (1 + .17f * Mathf.Clamp01(1 - (now-powerAt)/.38f));
        if (lastTick - released < 1.2f && now - released >= 1.2f) Status();
        lastTick = now;
        for (int i = 0; i < popups.Length; i++)
        {
            if (!popups[i].gameObject.activeSelf) continue;
            float u = (now - born[i]) / .75f;
            if (u >= 1) { popups[i].gameObject.SetActive(false); continue; }
            popups[i].rectTransform.anchoredPosition = new Vector2(side * (-208 - 73*i), -142 - 27*u);
            popups[i].alpha = Mathf.Min(1, (1-u)*4);
        }
    }
}
