using FrankRetarget;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Directs the BattleScene heavy takes on the existing paired animation and contact clock.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(13600)]
public sealed partial class BattleUltimate : MonoBehaviour
{
    [SerializeField] Shader energyShader, portraitShader, bladeShader;
    internal Material BladeMaterial { get; private set; }
    Vector3 strikeAxis, muzzle;
    float shotTime;

    [SerializeField] Camera view;
    FrankBattlePairPlayback pair;
    BattleUltimateScore score;
    Transform hand, chest, victim, victimHead;
    UltimateEnergyMesh energy;
    Volume grade;
    VolumeProfile profile;
    Light edge;
    GameObject contactMarker;

    ColorAdjustments color;
    LensDistortion distortion;
    float first, accent, finish, facing, effectAge, strength;
    int playbackId;
    Vector3 impact;
    bool released;

    internal void Gunshot(Vector3 origin, float time)
    {
        muzzle = origin;
        shotTime = time;
    }

    internal bool OwnsContact(GameObject effect) => contactMarker && contactMarker == effect;

    internal GameObject MarkContact(Vector3 position, Quaternion rotation)
    {
        contactMarker.transform.SetPositionAndRotation(position, rotation);
        return contactMarker;
    }

    public bool Directing(FrankBattlePairPlayback playback) =>
        isActiveAndEnabled && pair && pair == playback && pair.Playing && pair.PlaybackId == playbackId;

    internal void Begin(FrankBattlePairPlayback playback, CharacterCombat source, CharacterCombat target,
        CombatTripletData move, BattleSfxBank.Move timeline, float groundHeight)
    {
        Clear();
        if (!Application.isPlaying || !isActiveAndEnabled || !view || !energyShader ||
            !BattleUltimateScore.TryFind(move.moveName, out score)) return;
        var hits = BattleHitDamageSequence.ContactTimes(timeline, playback.Duration);
        if (hits.Length == 0) return;
        first = hits[0];
        accent = hits[(hits.Length - 1) / 2];
        finish = hits[hits.Length - 1];
        pair = playback;
        playbackId = playback.PlaybackId;
        chest = source.Animator.GetBoneTransform(HumanBodyBones.Chest);
        victim = target.Animator.GetBoneTransform(HumanBodyBones.Chest);
        victimHead = target.Animator.GetBoneTransform(HumanBodyBones.Head);
        victimLeftShoulder = target.Animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        victimRightShoulder = target.Animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        victimHips = target.Animator.GetBoneTransform(HumanBodyBones.Hips);
        hand = source.Animator.GetBoneTransform(score.offHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        facing = Mathf.Sign(target.transform.position.x - source.transform.position.x);
        if (energy == null) PrepareStage();
        energy.floorHeight = groundHeight;
        BindWindup(source.Animator);
        BindPortrait(source.Animator);
        BindPortrait(target.Animator);
        RetireUnusedPortraits();
        if (BladeMaterial) BladeMaterial.SetColor("_EdgeColor", score.tint.linear);
        color.colorFilter.Override(Color.Lerp(Color.white, score.tint, .095f));
        grade.enabled = true;
        edge.enabled = true;
    }

    void PrepareStage()
    {
        energy = new UltimateEnergyMesh(transform, energyShader);
        if (bladeShader) BladeMaterial = new Material(bladeShader) { name = "Ultimate cutting edge" };
        var stage = energy.Root;
        contactMarker = new GameObject("Ultimate contact");
        contactMarker.transform.SetParent(stage.transform, false);
        grade = stage.AddComponent<Volume>();
        grade.isGlobal = true;
        grade.priority = 80;
        grade.weight = 0;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        grade.sharedProfile = profile;
        color = profile.Add<ColorAdjustments>();
        color.contrast.Override(9);
        color.saturation.Override(-4);
        color.postExposure.Override(-.65f);
        var vignette = profile.Add<Vignette>();
        vignette.intensity.Override(.23f);
        vignette.smoothness.Override(.65f);
        distortion = profile.Add<LensDistortion>();
        distortion.intensity.Override(0);
        var lamp = new GameObject("Ultimate edge light");
        lamp.transform.SetParent(stage.transform, false);
        edge = lamp.AddComponent<Light>();
        edge.type = LightType.Point;
        edge.shadows = LightShadows.None;
        edge.range = 4.5f;
    }

    static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
    float Recovery(float t) => Ease(finish + .09f, finish + .63f, t);
    bool At(float seconds, float cue) => Mathf.Abs(seconds - cue) < .0001f;

    internal float StageWeight => grade && grade.enabled ? grade.weight : 0;

    internal float Rate(FrankBattlePairPlayback playback)
    {
        if (!Directing(playback) || pair.IsRecovering) return 1;
        float t = pair.SampleTime;
        float windup = 1 - Ease(0, Mathf.Min(first, .28f), t);
        float brace = Ease(finish - .18f, finish - .045f, t);
        float release = Ease(finish + .012f, finish + .12f, t);
        return Mathf.Lerp(Mathf.Lerp(1, .68f, windup), .24f, brace * (1 - release));
    }

    internal float Hold(BattleVfxPlayer.Impact hit, float normal)
    {
        if (!Directing(hit.playback)) return normal;
        if (At(hit.seconds, finish)) return Mathf.Max(.125f, normal);
        if (At(hit.seconds, accent)) return Mathf.Max(.075f, normal);
        return normal * .55f;
    }

    internal bool FinalBeat(BattleVfxPlayer.Impact hit) => Directing(hit.playback) && At(hit.seconds, finish);

    internal void Contact(BattleVfxPlayer.Impact hit, Vector3 velocity)
    {
        if (!Directing(hit.playback) || released) return;
        if (hit.kind == BattleVfxPlayer.ContactKind.Ground && !At(hit.seconds, finish) && !hit.cue.damageOnLanding) return;
        released = At(hit.seconds, finish);
        if (released) SetReactionView();
        var lane = Vector3.right * facing;
        strikeAxis = velocity.sqrMagnitude > .000016f ? velocity.normalized
            : Quaternion.AngleAxis(score.strokeAngle * facing, Vector3.forward) * lane;
        energy.ClearTracer();
        if (hit.cue.contactSource == "Gun" && At(hit.seconds, shotTime))
        {
            Vector3 travel = hit.position - muzzle;
            if (travel.sqrMagnitude > .01f)
            {
                strikeAxis = travel.normalized;
                energy.SetTracer(muzzle, hit.position);
            }
        }
        strength = released ? 1 : At(hit.seconds, accent) ? .62f : .24f;
        effectAge = 0;
        impact = hit.kind != BattleVfxPlayer.ContactKind.Ground && hit.cue.impactAtWeaponTip
            ? contactMarker.transform.position : hit.position;
    }

    void LateUpdate()
    {
        if (!pair) return;
        if (!Directing(pair) || !hand || !victim || pair.IsRecovering) { Clear(); return; }
        float t = pair.SampleTime;
        float weight = (1 - Recovery(t)) * Ease(-.04f, .15f, t);
        float charge = (1 - Ease(first * .68f, first, t)) * Ease(-.06f, first * .30f, t);
        float brace = Ease(finish - .36f, finish - .07f, t) * (1 - Ease(finish, finish + .055f, t));
        float pulse = strength * (1 - Ease(0, .43f, effectAge));
        grade.weight = weight;
        color.postExposure.value = -.19f - brace * .18f + pulse * .09f;
        distortion.intensity.value = -.055f * pulse;
        edge.color = score.tint;
        edge.intensity = weight * (1.4f + charge * 1.8f + pulse * 4);
        edge.transform.position = Vector3.Lerp(hand.position, impact, pulse) + Vector3.forward * .32f;
        UpdatePortrait(weight, charge, pulse);
        SampleSwing(t);
        energy.Draw(score, view.transform, hand.position, facing, t, released ? 0 : Mathf.Max(charge, brace * .70f),
            impact, strikeAxis, effectAge, strength, released);
        if (Time.timeScale > 0) effectAge += Time.deltaTime;
    }

    internal void Clear()
    {
        RestorePortrait();
        swingAnchor = null;
        energy?.ClearSwing();
        shotTime = float.NegativeInfinity;
        energy?.ClearTracer();
        pair = null;
        strength = 0;
        effectAge = 1;
        released = false;
        if (grade) { grade.weight = 0; grade.enabled = false; }
        if (edge) edge.enabled = false;
        energy?.Hide();
    }

    void OnDisable() => Clear();

    void OnDestroy()
    {
        DisposePortrait();
        if (BladeMaterial) Destroy(BladeMaterial);
        energy?.Dispose();
        if (profile)
        {
            foreach (var component in profile.components) Destroy(component);
            Destroy(profile);
        }
    }
}
