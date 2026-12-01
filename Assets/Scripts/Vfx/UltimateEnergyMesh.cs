using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One reusable draw for the luminous paths. Width is measured in arena units.</summary>
internal sealed class UltimateEnergyMesh
{
    internal GameObject Root { get; }
    readonly Mesh mesh;
    readonly MeshRenderer renderer;
    readonly Material material;
    readonly List<Vector3> positions = new(2048);
    readonly List<Vector2> uv = new(2048);
    readonly List<Color> colors = new(2048);
    readonly List<int> indices = new(4096);
    readonly Vector3[] path = new Vector3[49];
    Matrix4x4 local;
    Vector3 eye;
    Color tint;
    const float Tau = Mathf.PI * 2;

    internal UltimateEnergyMesh(Transform parent, Shader shader)
    {
        Root = new GameObject("Ultimate strokes");
        Root.transform.SetParent(parent, false);
        mesh = new Mesh { name = "Ultimate energy paths" };
        mesh.MarkDynamic();
        material = new Material(shader) { name = "Ultimate energy" };
        Root.AddComponent<MeshFilter>().sharedMesh = mesh;
        renderer = Root.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        renderer.enabled = false;
    }

    internal void Draw(BattleUltimateScore score, Transform camera, Vector3 hand, float facing,
        float time, float charge, Vector3 hit, float age, float strength, bool final)
    {
        positions.Clear();
        uv.Clear();
        colors.Clear();
        indices.Clear();
        tint = score.tint;
        eye = camera.position;
        local = Root.transform.worldToLocalMatrix;
        Vector3 lane = Vector3.right * facing;
        if (charge > .015f)
        {
            Charge(hand, lane, time, charge, score);
            Glow(hand, camera, .22f + .14f * charge, charge * .52f);
        }
        float life = final ? .48f : .19f;
        if (age < life && strength > 0)
        {
            float u = Mathf.Clamp01(age / life);
            float spread = 1 - (1 - u) * (1 - u);
            float size = (.45f + .83f * spread) * Mathf.Lerp(.42f, 1.25f, strength);
            Vector3 axis = Quaternion.AngleAxis(score.strokeAngle * facing, Vector3.forward) * lane;
            if (final || strength > .5f)
                Signature(score, hit, lane, axis, size, u);
            if (final || strength > .5f)
                Glow(hit, camera, size * (final ? .71f : .40f), .50f * (1 - u));
            Sparks(hit, lane, axis, size, strength, u);
            if (final)
            {
                Vector3 ground = new Vector3(hit.x, floorHeight + .045f, hit.z);
                float radius = .22f + spread * 1.72f;
                Arc(ground, lane, Vector3.forward, radius, radius, .08f, 3.04f, .055f, 1 - u);
                Arc(ground, lane, Vector3.forward, radius, radius, 3.28f, 6.2f, .055f, 1 - u);
            }
        }
        renderer.enabled = positions.Count != 0;
        if (!renderer.enabled) return;
        mesh.Clear();
        mesh.SetVertices(positions);
        mesh.SetUVs(0, uv);
        mesh.SetColors(colors);
        mesh.SetTriangles(indices, 0, true);
    }

    internal float floorHeight;

    void Charge(Vector3 hand, Vector3 lane, float time, float weight, BattleUltimateScore score)
    {
        Vector3 up = Vector3.up;
        float radius = .12f + .23f * (1 - weight);
        Vector3 plane = (lane * .55f + Vector3.forward * .84f).normalized;
        float spin = time * (score.offHand ? -6 : 6);
        Arc(hand, plane, up, radius, radius * 1.14f, spin, spin + 4.8f, .036f, weight);
        Arc(hand, lane, (up * .4f + Vector3.back).normalized, radius * 1.4f, radius,
            2 - spin, 6.6f - spin, .025f, weight);
        for (int i = 0; i < 3; i++)
        {
            float a = spin * .35f + Tau * i / 3f;
            Vector3 outer = lane * Mathf.Cos(a) + up * Mathf.Sin(a) + Vector3.forward * .3f;
            Bolt(hand + outer * (.24f + .34f * weight), hand, .05f, .021f, weight, i + Mathf.Floor(time * 14));
        }
    }

    void Signature(BattleUltimateScore score, Vector3 hit, Vector3 lane, Vector3 axis, float size, float u)
    {
        Vector3 up = Vector3.up;
        Vector3 normal = new Vector3(-axis.y, axis.x, .12f).normalized;
        float fade = 1 - u;
        for (int i = 0; i < score.strokes; i++)
        {
            float f = score.strokes == 1 ? .5f : (float)i / (score.strokes - 1);
            switch (score.shape)
            {
                case BattleUltimateScore.Shape.Halo:
                    Vector3 plane = (Vector3.forward + lane * (.24f + f * .5f)).normalized;
                    float radius = size * (.58f + f * .48f);
                    Arc(hit + lane * size * f * .48f, up, plane, radius, radius,
                        .2f + f * 2, 6.15f + f * 2, .075f - f * .025f, fade);
                    break;
                case BattleUltimateScore.Shape.Crescent:
                    Arc(hit - axis * size * .12f, axis, normal, size * (1 + f * .35f),
                        size * (.75f + f * .28f), -1.65f + f * .65f + u * .65f,
                        1.70f + f * .2f + u * .65f, .105f - f * .045f, fade);
                    break;
                case BattleUltimateScore.Shape.Split:
                    var edge = Quaternion.AngleAxis((f - .5f) * 92, Vector3.forward) * axis;
                    Streak(hit - edge * size * 1.25f, hit + edge * size * 1.55f, .085f, fade);
                    break;
                case BattleUltimateScore.Shape.Lance:
                case BattleUltimateScore.Shape.Tracer:
                    float drift = (f - .5f) * size * .48f;
                    Vector3 end = hit + axis * size * (1.3f + f * .6f) + normal * drift;
                    if (score.shape == BattleUltimateScore.Shape.Tracer)
                        Streak(hit - axis * size * (.8f - f * .38f) + normal * drift, end, .055f, fade);
                    else
                        Bolt(hit - axis * size * .75f, end, .09f, .062f, fade, i + 3);
                    break;
                case BattleUltimateScore.Shape.Coil:
                    for (int j = 0; j < path.Length; j++)
                    {
                        float v = (float)j / (path.Length - 1);
                        float theta = Tau * (v + f * .63f + u * .26f);
                        path[j] = hit + lane * ((v - .35f) * size * 1.65f)
                            + (up * Mathf.Sin(theta) + Vector3.forward * Mathf.Cos(theta)) * size * (.28f + .34f * v);
                    }
                    Ribbon(path.Length, .06f, fade);
                    break;
                case BattleUltimateScore.Shape.Fault:
                    Vector3 ground = new Vector3(hit.x, floorHeight + .045f, hit.z);
                    Vector3 foot = ground + lane * (f - .35f) * size * 2.3f + Vector3.forward * .12f;
                    Bolt(foot, hit + up * size * (.45f + .8f * Mathf.Sin(Mathf.PI * f))
                        + lane * (f - .52f) * size * 1.45f, .13f, .065f, fade, i + 8);
                    break;
            }
        }
    }

    void Sparks(Vector3 hit, Vector3 lane, Vector3 axis, float size, float strength, float u)
    {
        int count = 5 + Mathf.RoundToInt(10 * strength);
        for (int i = 0; i < count; i++)
        {
            float a = i * 2.39996f;
            Vector3 dir = (axis * .72f + lane * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a)
                + Vector3.forward * (.18f + .42f * Mathf.Sin(a * 3))).normalized;
            float speed = .55f + Mathf.Repeat(i * .618f, 1) * .95f;
            Vector3 p = hit + dir * size * speed * (.22f + 1.15f * u) - Vector3.up * u * u * .32f;
            Streak(p - dir * size * (.1f + .2f * (1 - u)), p, .018f + strength * .014f, 1 - u);
        }
    }

    void Glow(Vector3 center, Transform camera, float radius, float opacity)
    {
        Color glow = tint;
        glow.a = opacity;
        int n = positions.Count;
        center += (eye - center).normalized * .055f;
        for (int j = 0; j < 4; j++)
        {
            float x = (j & 1) == 0 ? -1 : 1;
            float y = j < 2 ? -1 : 1;
            positions.Add(local.MultiplyPoint3x4(center + (camera.right * x + camera.up * y) * radius));
            uv.Add(new Vector2(x, y + 4));
            colors.Add(glow);
        }
        indices.Add(n);
        indices.Add(n + 2);
        indices.Add(n + 1);
        indices.Add(n + 1);
        indices.Add(n + 2);
        indices.Add(n + 3);
    }

    void Streak(Vector3 from, Vector3 to, float width, float opacity)
    {
        path[0] = from;
        path[1] = Vector3.Lerp(from, to, .43f);
        path[2] = to;
        Ribbon(3, width, opacity);
    }

    void Arc(Vector3 center, Vector3 a, Vector3 b, float rx, float ry, float start, float end,
        float width, float opacity)
    {
        const int count = 41;
        for (int i = 0; i < count; i++)
        {
            float angle = Mathf.Lerp(start, end, (float)i / (count - 1));
            path[i] = center + a * (Mathf.Cos(angle) * rx) + b * (Mathf.Sin(angle) * ry);
        }
        Ribbon(count, width, opacity);
    }

    void Bolt(Vector3 from, Vector3 to, float noise, float width, float opacity, float seed)
    {
        for (int j = 0; j < 9; j++)
        {
            float t = j / 8f;
            float envelope = Mathf.Sin(Mathf.PI * t) * noise;
            path[j] = Vector3.Lerp(from, to, t) + new Vector3(Mathf.Sin(seed + j * 4.3f),
                Mathf.Sin(seed * 2.1f + j * 3.9f), Mathf.Cos(seed + j * 2.1f)) * envelope;
        }
        Ribbon(9, width, opacity);
    }

    void Ribbon(int count, float width, float opacity)
    {
        Color color = tint;
        color.a = opacity;
        for (int j = 0; j < count; j++)
        {
            Vector3 p = path[j];
            float t = (float)j / (count - 1);
            Vector3 tangent = path[Mathf.Min(count - 1, j + 1)] - path[Mathf.Max(0, j - 1)];
            Vector3 side = Vector3.Cross(tangent, eye - p).normalized;
            side *= width * (.045f + .955f * Mathf.Sin(Mathf.PI * t));
            int n = positions.Count;
            positions.Add(local.MultiplyPoint3x4(p - side));
            positions.Add(local.MultiplyPoint3x4(p + side));
            uv.Add(new Vector2(-1, t));
            uv.Add(new Vector2(1, t));
            colors.Add(color);
            colors.Add(color);
            if (j == 0) continue;
            indices.Add(n - 2);
            indices.Add(n - 1);
            indices.Add(n);
            indices.Add(n);
            indices.Add(n - 1);
            indices.Add(n + 1);
        }
    }

    internal void Hide() => renderer.enabled = false;

    internal void Dispose()
    {
        Object.Destroy(mesh);
        Object.Destroy(material);
        if (Root) Object.Destroy(Root);
    }
}
