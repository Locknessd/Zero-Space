using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>One reusable draw for the luminous paths. Width is measured in arena units.</summary>
internal sealed partial class UltimateEnergyMesh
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
        float time, float charge, Vector3 hit, Vector3 strike, float age, float strength, bool final)
    {
        positions.Clear();
        uv.Clear();
        colors.Clear();
        indices.Clear();
        tint = score.tint.linear;
        eye = camera.position;
        local = Root.transform.worldToLocalMatrix;
        Vector3 lane = Vector3.right * facing;
        if (charge > .015f)
        {
            Charge(hand, lane, time, charge, score);
            Glow(hand, camera, .22f + .14f * charge, charge * .52f);
        }
        DrawSwing(time);
        float life = final ? .54f : .26f;
        if (age < life && strength > 0)
            DrawContact(score, camera, hit, lane, strike, age / life, strength, final);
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
        float radius = .09f + .14f * (1 - weight);
        Vector3 plane = (lane * .55f + Vector3.forward * .84f).normalized;
        float spin = time * (score.offHand ? -4 : 4);
        if (score.shape == BattleUltimateScore.Shape.Halo || score.shape == BattleUltimateScore.Shape.Coil)
        {
            Arc(hand, plane, up, radius, radius * 1.14f, spin, spin + 4.8f, .025f, weight);
            Arc(hand, lane, (up * .4f + Vector3.back).normalized, radius * 1.16f, radius,
                2 - spin, 5.6f - spin, .014f, weight);
        }
        int count = score.shape == BattleUltimateScore.Shape.Tracer ? 2 : 3;
        for (int i = 0; i < count; i++)
        {
            float a = spin * .35f + Tau * i / count;
            Vector3 outer = lane * Mathf.Cos(a) + up * Mathf.Sin(a) + Vector3.forward * .3f;
            float gather = 1 - Mathf.Repeat(time * 2 + i * .39f, 1);
            Vector3 source = hand + outer * (.16f + .24f * gather);
            Bolt(source, hand, .033f * gather, .012f + .006f * gather, weight * gather, i + Mathf.Floor(time * 13));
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
