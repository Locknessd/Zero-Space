using System;
using Unity.Profiling;
using UnityEngine;

public sealed partial class BattleWeaponTrails
{
    static readonly ProfilerMarker SamplingMarker = new ProfilerMarker("BOM.VFX.TrailSampling");

    public GameObject Play(BattleSfxBank.Cue cue)
    {
        if (!isActiveAndEnabled || !material || !owner || !owner.Playing) return null;
        Window window = null;
        foreach (var candidate in windows)
            if (ReferenceEquals(candidate.cue, cue))
            {
                window = candidate;
                break;
            }
        if (window == null) return null;
        var trail = pool.Find(t => t.root && !t.root.activeSelf);
        if (trail == null)
        {
            if (pool.Count >= maxTrails) return null;
            if (!poolRoot)
            {
                var host = new GameObject("Weapon trail pool");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(host, gameObject.scene);
                poolRoot = host.transform;
            }
            trail = new Trail { root = new GameObject("Weapon trail") };
            trail.root.SetActive(false);
            trail.root.transform.SetParent(poolRoot, false);
            pool.Add(trail);
        }
        trail.window = window;
        trail.style = style;
        trail.clock = cue.seconds;
        trail.sampleOffset = 0;
        foreach (var strip in trail.strips)
        {
            strip.inner.Clear();
            strip.tip.Clear();
            strip.mesh.Clear();
        }
        candidates.Clear();
        before.Clear();
        var renderers = owner.AttackerActor?.Pose?.weaponRenderers;
        if (renderers == null) return null;
        foreach (var renderer in renderers)
            if (Usable(renderer) && IsShield(renderer) == window.shield) candidates.Add(renderer);
        float displayed = owner.SampleTime;
        try
        {
            owner.EvaluateAt(Mathf.Max(0, cue.seconds - 1f / 30f));
            foreach (var renderer in candidates)
                if (ReadGeometry(renderer)) before[renderer] = WorldTip(renderer);
            owner.EvaluateAt(cue.seconds);
            Renderer fastest = null, second = null;
            float speed = -1, secondSpeed = -1;
            foreach (var renderer in candidates)
            {
                if (!ReadGeometry(renderer) || !before.TryGetValue(renderer, out var previous)) continue;
                float movement = (WorldTip(renderer) - previous).sqrMagnitude;
                if (movement > speed)
                {
                    second = fastest;
                    secondSpeed = speed;
                    fastest = renderer;
                    speed = movement;
                }
                else if (movement > secondSpeed)
                {
                    second = renderer;
                    secondSpeed = movement;
                }
            }
            if (!fastest) return null;
            int count = !window.shield && owner.Move.weapon == TrumpWeaponManager.WeaponType.DualDaggers &&
                second && secondSpeed >= speed * .3f ? 2 : 1;
            while (trail.strips.Count < count) AddStrip(trail);
            for (int i = 0; i < trail.strips.Count; i++)
            {
                var strip = trail.strips[i];
                strip.source = i < count ? i == 0 ? fastest : second : null;
                strip.thrustAxis = Vector3.zero;
                strip.thrustDirection = Vector3.zero;
                strip.mesh.Clear();
                strip.meshRenderer.sharedMaterial = directedMaterial ? directedMaterial :
                    !window.shield && style.material ? style.material : material;
                if (!strip.source || !ReadGeometry(strip.source)) continue;
                if (directedMaterial)
                {
                    strip.source.GetSharedMaterials(finishSlots);
                    var edge = finishSlots.Count > 0 ? finishSlots[finishSlots.Count - 1] : null;
                    edgeProperties ??= new MaterialPropertyBlock();
                    edgeProperties.Clear();
                    if (edge && edge.HasProperty(Inlay)) edgeProperties.SetColor(Inlay, edge.GetColor(Inlay));
                    strip.meshRenderer.SetPropertyBlock(edgeProperties);
                }
                else strip.meshRenderer.SetPropertyBlock(null);
                ChooseEndpoints(strip);
            }
            // Keep the authored sampling density, but evaluate only the portion due now.
            // Baking the complete future sweep here used up to 97 full pair evaluations
            // on the contact frame, including retargeting and grounding both fighters.
            int sampleRate = style.weapon == TrumpWeaponManager.WeaponType.Assassin ? 240 : 120;
            int steps = Mathf.Clamp(Mathf.CeilToInt((window.end - window.start) * sampleRate), 2, 96);
            trail.sampleStep = (window.end - window.start) / steps;
            trail.sampleSteps = steps;
            int budget = MaximumPoseSamplesPerCall;
            SampleThrough(trail, cue.seconds, ref budget);
            owner.EvaluateAt(cue.seconds);
            trail.root.name = window.shield ? "Shield sweep" : style.weapon + " " + cue.group;
            trail.root.SetActive(true);
            Draw(trail, cue.seconds);
            return trail.root;
        }
        finally { if (owner && owner.Playing) owner.EvaluateAt(displayed); }
    }

    void SampleThrough(Trail trail, float seconds, ref int budget)
    {
        if (!owner || !owner.Playing || trail.sampleStep <= 0 || budget <= 0) return;
        using (SamplingMarker.Auto())
        {
            int goal = Mathf.Clamp(Mathf.CeilToInt((seconds - trail.window.start) / trail.sampleStep),
                0, trail.sampleSteps);
            int next = trail.sampleOffset + trail.strips[0].tip.Count;
            if (next > goal) return;
            // After a long stall, discard unseen ribbon history rather than running
            // a catch-up burst. This never skips or reschedules authoritative hit cues.
            if (goal - next + 1 > budget)
            {
                trail.sampleOffset = next = Mathf.Max(next, goal - budget + 1);
                foreach (var strip in trail.strips)
                {
                    strip.inner.Clear();
                    strip.tip.Clear();
                }
            }
            int count = 0;
            for (; next <= goal && budget > 0; next++, budget--)
            {
                owner.EvaluateAt(trail.window.start + trail.sampleStep * next);
                foreach (var strip in trail.strips)
                    if (strip.source && ReadGeometry(strip.source)) SampleEndpoints(trail, strip);
                SampledPoseCount++;
                count++;
            }
            MaximumObservedSampleBatch = Mathf.Max(MaximumObservedSampleBatch, count);
        }
    }

    void SampleEndpoints(Trail trail, Strip strip)
    {
        var matrix = strip.source.transform.localToWorldMatrix;
        Vector3 grip = matrix.MultiplyPoint3x4(geometry[strip.baseIndex]);
        Vector3 tip = matrix.MultiplyPoint3x4(geometry[strip.tipIndex]);
        float start = trail.window.shield ? .62f : trail.window.cue.group == "thrust_swing"
            ? trail.style.thrustBladeStart : trail.style.bladeStart;
        Vector3 inner = Vector3.Lerp(grip, tip, start);
        if (trail.window.cue.group == "thrust_swing" && trail.style.thrustWidth > 0)
        {
            if (strip.thrustDirection.sqrMagnitude < .5f)
            {
                strip.thrustDirection = (tip - inner).normalized;
                Vector3 forward = view ? view.transform.forward : Vector3.forward;
                strip.thrustAxis = Vector3.Cross(forward, strip.thrustDirection).normalized;
                if (strip.thrustAxis.sqrMagnitude < .5f)
                    strip.thrustAxis = view ? view.transform.up : Vector3.up;
            }
            inner = WidenThrust(inner, tip, strip.thrustAxis, trail.style.thrustWidth);
        }
        strip.inner.Add(inner);
        strip.tip.Add(tip);
    }

}
