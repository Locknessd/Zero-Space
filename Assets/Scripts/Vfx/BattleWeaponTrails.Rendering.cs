using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class BattleWeaponTrails
{
    void AddStrip(Trail trail)
    {
        var child = new GameObject("Swept blade");
        child.transform.SetParent(trail.root.transform, false);
        var mesh = new Mesh { name = "Animated weapon ribbon", hideFlags = HideFlags.HideAndDontSave };
        mesh.MarkDynamic();
        child.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = child.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        trail.strips.Add(new Strip { mesh = mesh, meshRenderer = renderer });
    }

    public void Advance(float seconds)
    {
        if (!isActiveAndEnabled || !float.IsFinite(seconds)) return;
        if (owner && attacker)
        {
            float limit = Mathf.Max(.25f, discontinuityDistance);
            if (owner.PlaybackId != playbackId ||
                (attacker.transform.position - lastRootPosition).sqrMagnitude > limit * limit)
            {
                Clear();
                return;
            }
            lastRootPosition = attacker.transform.position;
        }
        float displayed = owner && owner.Playing ? owner.SampleTime : seconds;
        try
        {
            int budget = MaximumPoseSamplesPerCall;
            foreach (var trail in pool)
                if (trail.root && trail.root.activeSelf)
                {
                    trail.clock = seconds;
                    if (seconds > trail.window.end + trail.style.lifetime) trail.root.SetActive(false);
                    else
                    {
                        SampleThrough(trail, seconds, ref budget);
                        if (owner && owner.Playing && Mathf.Abs(owner.SampleTime - seconds) > .000001f)
                            owner.EvaluateAt(seconds);
                        Draw(trail, seconds);
                    }
                }
        }
        finally
        {
            if (owner && owner.Playing && Mathf.Abs(owner.SampleTime - displayed) > .000001f)
                owner.EvaluateAt(displayed);
        }
    }

    void Draw(Trail trail, float seconds)
    {
        float life = trail.window.shield ? .07f : trail.style.lifetime;
        float from = Mathf.Max(trail.window.start, seconds - life), to = Mathf.Min(seconds, trail.window.end);
        from = Mathf.Max(from, trail.window.start + trail.sampleOffset * trail.sampleStep);
        foreach (var strip in trail.strips)
        {
            vertices.Clear();
            colors.Clear();
            uvs.Clear();
            triangles.Clear();
            if (strip.tip.Count < 2 || to <= from)
            {
                strip.mesh.Clear();
                continue;
            }
            Add(from);
            for (float t = trail.window.start + (trail.sampleOffset + 1) * trail.sampleStep;
                t < to; t += trail.sampleStep)
                if (t > from) Add(t);
            Add(to);
            for (int i = 0; i < vertices.Count / 2 - 1; i++)
            {
                int v = i * 2;
                triangles.Add(v);
                triangles.Add(v + 1);
                triangles.Add(v + 3);
                triangles.Add(v);
                triangles.Add(v + 3);
                triangles.Add(v + 2);
            }
            strip.mesh.Clear();
            strip.mesh.SetVertices(vertices);
            strip.mesh.SetColors(colors);
            strip.mesh.SetUVs(0, uvs);
            strip.mesh.SetTriangles(triangles, 0);
            strip.mesh.RecalculateBounds();

            void Add(float time)
            {
                float index = Mathf.Clamp((time - trail.window.start) / trail.sampleStep - trail.sampleOffset,
                    0, strip.tip.Count - 1);
                int lo = Mathf.Min(Mathf.FloorToInt(index), strip.tip.Count - 2);
                float blend = index - lo;
                // The pool has an identity transform. Old points remain in world space
                // instead of rotating an entire crescent with the current grip.
                Vector3 inner = Vector3.Lerp(strip.inner[lo], strip.inner[lo + 1], blend);
                Vector3 tip = Vector3.Lerp(strip.tip[lo], strip.tip[lo + 1], blend);
                // Pin the leading edge to the current blade pose even at a sharp
                // change of direction between authored samples.
                if (time == seconds && owner && owner.Playing && strip.source && ReadGeometry(strip.source))
                {
                    var matrix = strip.source.transform.localToWorldMatrix;
                    Vector3 grip = matrix.MultiplyPoint3x4(geometry[strip.baseIndex]);
                    tip = matrix.MultiplyPoint3x4(geometry[strip.tipIndex]);
                    float start = trail.window.shield ? .62f : trail.window.cue.group == "thrust_swing"
                        ? trail.style.thrustBladeStart : trail.style.bladeStart;
                    inner = Vector3.Lerp(grip,tip,start);
                    if (strip.thrustAxis.sqrMagnitude > .5f)
                        inner = WidenThrust(inner, tip, strip.thrustAxis, trail.style.thrustWidth);
                }
                // The held part of a straight stab has almost no swept area.
                // A small glint tail along the blade keeps it readable; its
                // leading point still sits exactly on the sampled weapon tip.
                if (strip.thrustDirection.sqrMagnitude > .5f)
                {
                    Vector3 tail = strip.thrustDirection *
                        (trail.style.thrustWidth * Mathf.Clamp01((to - time) / life));
                    inner -= tail;
                    tip -= tail;
                }
                float freshness = Mathf.Clamp01(1 - (seconds - time) / life);
                // Collapse the old ribbon toward its sampled tip for a clean tail.
                // The leading edge and every sampled blade tip stay on the real weapon path.
                inner = Vector3.Lerp(tip, inner, Mathf.SmoothStep(.08f, 1, freshness));
                vertices.Add(inner);
                vertices.Add(tip);
                Color color = trail.window.shield ? new Color(1, .88f, .48f, .65f) : trail.style.color;
                color.a *= freshness * freshness;
                colors.Add(color);
                colors.Add(color);
                uvs.Add(new Vector2(0, time));
                uvs.Add(new Vector2(1, time));
            }
        }
    }

}
