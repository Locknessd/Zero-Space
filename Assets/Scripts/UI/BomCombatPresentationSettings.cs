using UnityEngine;

/// <summary>Presentation only. No damage, clocks, network or encoding configuration lives here.</summary>
[CreateAssetMenu(menuName = "BOM/Combat presentation")]
public sealed class BomCombatPresentationSettings : ScriptableObject
{
    [Header("Health geometry / 1920x1080 design units")]
    [Range(24, 48)] public float barHeight = 36;
    [Range(1, 4)] public float borderWidth = 2;
    public bool leftFillFromRight;
    public bool rightFillFromRight = true;
    public bool segments = true;
    public Color leftHealth = new Color(.05f, .94f, .70f);
    public Color rightHealth = new Color(1, .38f, .15f);
    public Color empty = new Color(.022f, .032f, .047f, .98f);
    public Color border = new Color(.68f, .79f, .85f);
    public Color trail = new Color(1, .94f, .70f);
    public Color amber = new Color(1, .73f, .12f);
    public Color danger = new Color(1, .20f, .10f);
    [Range(0, 1)] public float amberThreshold = .5f;
    [Range(0, 1)] public float dangerThreshold = .25f;
    [Range(0, 1)] public float criticalThreshold = .1f;
    [Range(0, .3f)] public float criticalPulse = .12f;
    [Header("Health animation / unscaled seconds")]
    [Range(.05f, .4f)] public float mainSeconds = .15f;
    [Range(0, 1)] public float trailHold = .4f;
    [Range(.1f, 1)] public float trailSeconds = .45f;
    [Range(.04f, .2f)] public float flashSeconds = .1f;
    [Range(0, 1)] public float flashIntensity = .85f;
    [Range(.1f, .4f)] public float punchSeconds = .22f;
    [Range(1, 1.4f)] public float punchScale = 1.22f;
    [Range(0, 8)] public float lightShake = 3;
    [Range(0, 10)] public float heavyShake = 7;
    [Range(.06f, .3f)] public float shakeSeconds = .16f;
    [Range(.01f, .4f)] public float heavyLossFraction = .12f;
    [Header("Pooled damage numbers")]
    [Range(4, 20)] public int damagePoolSize = 12;
    [Range(24, 64)] public int damageFontSize = 42;
    [Range(.4f, 1.2f)] public float damageLifetime = .8f;
    public Color damageColor = new Color(1, .9f, .48f);
    public Color heavyDamageColor = new Color(1, .43f, .15f);
    [Header("K.O. / unscaled seconds; never pauses combat")]
    public string koCaption = "K.O.";
    public Color koColor = new Color(1, .49f, .11f);
    [Range(120, 240)] public int koFontSize = 206;
    [Min(.02f)] public float impactSeconds = .12f;
    [Min(.1f)] public float entranceSeconds = .28f;
    [Min(.1f)] public float holdSeconds = 1.2f;
    [Min(.1f)] public float exitSeconds = .7f;
    [Range(1, 2.3f)] public float initialScale = 1.95f;
    [Range(.8f, 1)] public float impactScale = .93f;
    [Range(1, 1.2f)] public float overshootScale = 1.07f;
    [Header("Optional cinematic accents; essential HP / K.O. stay enabled")]
    public bool cinematicFx = true;
    [Range(0, .35f)] public float backgroundDim = .18f;
    [Range(0, .3f)] public float koFlash = .18f;
    [Range(0, 10)] public float koShake = 5;
    [Range(0, 1)] public float burstIntensity = .55f;
    [Range(0, 1)] public float soundVolume = .65f;
    [Header("Final zero-HP contact / local character animation only")]
    public bool finishingMotion = true;
    [Range(0, .3f)] public float finishingFreezeSeconds = .16f;
    [Range(.1f, .8f)] public float finishingSpeed = .22f;
    [Range(.1f, 2)] public float finishingSlowSeconds = 1.15f;
    [Range(.05f, .5f)] public float finishingRecoverySeconds = .25f;
}
