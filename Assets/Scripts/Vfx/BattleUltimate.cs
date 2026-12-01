using System.Collections.Generic;
using FrankRetarget;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Directs the BattleScene heavy takes on the existing paired animation and contact clock.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(13600)]
public sealed partial class BattleUltimate : MonoBehaviour
{
    [SerializeField] Shader energyShader;
    [SerializeField] Camera view;
    FrankBattlePairPlayback pair;
    BattleUltimateScore score;
    Transform hand, chest, victim, victimHead;
    UltimateEnergyMesh energy;
    Volume grade;
    VolumeProfile profile;
    Light edge;
    ColorAdjustments color;
    LensDistortion distortion;
    float first, accent, finish, facing, effectAge, strength;
    int playbackId;
    Vector3 impact;
    bool released;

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
        hand = source.Animator.GetBoneTransform(score.offHand ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
        facing = Mathf.Sign(target.transform.position.x - source.transform.position.x);
        if (energy == null) PrepareStage();
        energy.floorHeight = groundHeight;
        BindWindup(source.Animator);
        color.colorFilter.Override(Color.Lerp(Color.white, score.tint, .095f));
        grade.enabled = true;
        edge.enabled = true;
    }

    void PrepareStage()
    {
        energy = new UltimateEnergyMesh(transform, energyShader);
        var stage = energy.Root;
        grade = stage.AddComponent<Volume>();
        grade.isGlobal = true;
        grade.priority = 80;
        grade.weight = 0;
        profile = ScriptableObject.CreateInstance<VolumeProfile>();
        grade.sharedProfile = profile;
        color = profile.Add<ColorAdjustments>();
        color.contrast.Override(16);
        color.saturation.Override(-12);
        color.postExposure.Override(-.65f);
        var vignette = profile.Add<Vignette>();
        vignette.intensity.Override(.38f);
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

    internal void Contact(BattleVfxPlayer.Impact hit)
    {
        if (!Directing(hit.playback) || released) return;
        released = At(hit.seconds, finish);
        strength = released ? 1 : At(hit.seconds, accent) ? .62f : .24f;
        effectAge = 0;
        impact = hit.position;
    }

    internal FrankCameraLibrary.Frame Shot(Vector3 center, List<Vector3> framingPoints)
    {
        float t = pair.SampleTime;
        float opening = Ease(0, Mathf.Min(first, .65f), t);
        float track = Ease(first * .65f, Mathf.Max(first, finish - .24f), t);
        float cut = Ease(finish - .14f, finish + .006f, t);
        float back = Recovery(t);
        var subject = chest ? chest.position : center;
        var opponent = victim ? victim.position : center;
        // Open on the faces and charged grip, widen for the travelling stroke, then cut in on the reaction.
        var faces = new Bounds(subject, Vector3.one * .32f);
        faces.Encapsulate(opponent);
        if (head) faces.Encapsulate(head.position + Vector3.up * .18f);
        if (victimHead) faces.Encapsulate(victimHead.position + Vector3.up * .18f);
        if (hand) faces.Encapsulate(hand.position);
        if (released) faces.Encapsulate(impact);
        faces.Expand(new Vector3(.44f, .32f, .24f));
        float close = Mathf.Max(1 - opening, cut * (1 - back));
        for (int i = 0; i < framingPoints.Count; i++)
            framingPoints[i] = Vector3.Lerp(framingPoints[i], faces.ClosestPoint(framingPoints[i]), close);
        Vector3 focus = Vector3.Lerp(center, faces.center, close * .85f);
        focus = Vector3.Lerp(focus, subject, .24f * (1 - opening));
        focus = Vector3.Lerp(focus, opponent, .35f * cut * (1 - back));
        focus = Vector3.Lerp(focus, center, back);
        float yaw = Mathf.Lerp(score.entryYaw, -score.entryYaw * .36f, track);
        yaw = Mathf.Lerp(yaw, score.finishYaw, cut) * facing;
        float pitch = Mathf.Lerp(-5f, 7f, opening);
        pitch = Mathf.Lerp(pitch, score.elevation, cut);
        float lens = Mathf.Lerp(31, 42, opening);
        lens = Mathf.Lerp(lens, 30, cut);
        float distance = Mathf.Lerp(2.65f, 4.5f, opening);
        distance = Mathf.Lerp(distance, 2.85f, cut);
        Vector3 offset = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward * distance;
        return new FrankCameraLibrary.Frame
        {
            focus = focus,
            position = focus + Vector3.Lerp(offset, new Vector3(0, .65f, 5), back),
            fov = Mathf.Lerp(lens, 42, back)
        };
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
        color.postExposure.value = -.64f - brace * .45f + pulse * .35f;
        distortion.intensity.value = -.12f * pulse;
        edge.color = score.tint;
        edge.intensity = weight * (1.4f + charge * 1.8f + pulse * 4);
        edge.transform.position = Vector3.Lerp(hand.position, victim.position, Mathf.Max(brace, pulse))
            + new Vector3(-facing * .35f, .45f, -.65f);
        energy.Draw(score, view.transform, hand.position, facing, t, Mathf.Max(charge, brace * .82f),
            impact, effectAge, strength, released);
        if (Time.timeScale > 0) effectAge += Time.deltaTime;
    }

    internal void Clear()
    {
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
        energy?.Dispose();
        if (profile)
        {
            foreach (var component in profile.components) Destroy(component);
            Destroy(profile);
        }
    }
}
