using UnityEngine;

internal sealed partial class UltimateEnergyMesh
{
    readonly Vector3[] swingPoints = new Vector3[20];
    readonly float[] swingTimes = new float[20];
    bool hasTracer;
    Vector3 muzzle, target;

    internal void SetTracer(Vector3 from, Vector3 to)
    {
        muzzle = from;
        target = to;
        hasTracer = true;
    }

    internal void ClearTracer() => hasTracer = false;

    int swingCount;
    float swingWidth;

    internal void ClearSwing() => swingCount = 0;

    internal void AppendSwing(Vector3 point, float seconds, float width)
    {
        if (swingCount > 0 && (seconds <= swingTimes[swingCount - 1] ||
            (swingPoints[swingCount - 1] - point).sqrMagnitude < .000025f)) return;
        if (swingCount == swingPoints.Length)
        {
            System.Array.Copy(swingPoints, 1, swingPoints, 0, swingCount - 1);
            System.Array.Copy(swingTimes, 1, swingTimes, 0, swingCount - 1);
            swingCount--;
        }
        swingWidth = width;
        swingTimes[swingCount] = seconds;
        swingPoints[swingCount++] = point;
    }

    void DrawSwing(float time)
    {
        int samples = 0;
        for (int i = 0; i < swingCount; i++)
            if (time - swingTimes[i] < .15f) path[samples++] = swingPoints[i];
        if (samples < 2) return;
        float fade = 1 - Mathf.Clamp01((time - swingTimes[swingCount - 1]) / .15f);
        Ribbon(samples, swingWidth, .86f * fade);
    }

    void DrawContact(BattleUltimateScore score, Transform camera, Vector3 hit, Vector3 lane,
        Vector3 axis, float u, float strength, bool final)
    {
        Vector3 side = Vector3.Cross(camera.forward, axis);
        if (side.sqrMagnitude < .04f) side = camera.up;
        side.Normalize();
        Vector3 depth = Vector3.Cross(axis, side).normalized;
        float spread = 1 - Mathf.Pow(1 - u, 3);
        float size = Mathf.Lerp(.37f, 1.04f, strength);
        float fade = 1 - Mathf.SmoothStep(0, 1, u);
        Vector3 origin = hit + (eye - hit).normalized * .145f;
        if (hasTracer && u < .46f)
        {
            float flight = Mathf.Clamp01(u / .46f);
            Vector3 from = Vector3.Lerp(muzzle, target, flight * flight);
            Streak(from, target, .022f * (1 - flight), 1 - flight);
            Vector3 ray = (target - muzzle).normalized;
            Vector3 lateral = Vector3.Cross(ray, camera.up);
            if (lateral.sqrMagnitude < .01f) lateral = Vector3.Cross(ray, camera.right);
            lateral.Normalize();
            Vector3 vertical = Vector3.Cross(ray, lateral);
            var savedTint = tint;
            tint = new Color(.18f, .71f, 1.0f);
            float radius = .055f + .085f * flight;
            Vector3 collar = muzzle + ray * (.04f + flight * .18f);
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Tau / 3 + flight;
                Arc(collar, lateral, vertical, radius, radius, angle, angle + 1.35f,
                    .012f * (1 - flight), .82f * (1 - flight));
            }
            Glow(muzzle, camera, .13f, .68f * (1 - flight));
            tint = savedTint;
        }
        if (u < .4f)
        {
            float flash = (1 - u / .4f) * (.48f + strength * .43f);
            Glow(origin, camera, (.19f + .11f * spread) * size, flash);
            Streak(origin - axis * .24f * size, origin + axis * .40f * size, size * .047f, flash);
        }
        if (strength >= .5f) StrikeMark(score, origin, axis, side, depth, size, spread, fade);
        int count = final ? 22 : strength > .5f ? 12 : 7;
        for (int i = 0; i < count; i++)
        {
            float a = i * 2.39996f + score.strokeAngle;
            float seed = Mathf.Repeat(.31f + i * .618034f, 1);
            float cone = .18f + seed * .94f;
            Vector3 velocity = (axis * (i % 5 == 0 ? -.46f : .88f) +
                side * (cone * Mathf.Cos(a)) + depth * (cone * Mathf.Sin(a))) * size * (.66f + seed * 1.3f);
            Vector3 p = origin + velocity * (.065f + spread) + Vector3.down * (u * u * .65f * size);
            p.y = Mathf.Max(floorHeight + .025f, p.y);
            Vector3 tail = velocity * (.06f + .13f * seed) * (1 - u);
            if (i % 4 == 0 && final)
                Splinter(p, tail, side, .013f + .018f * seed, fade);
            else
                Streak(p - tail, p,(.008f + .015f * seed) * size, fade * (.54f + .46f * seed));
        }
        if (final && hit.y - floorHeight < 1.85f)
        {
            Vector3 floor = new Vector3(hit.x, floorHeight + .025f, hit.z);
            float radius = .18f + spread * (score.shape == BattleUltimateScore.Shape.Fault ? 2.0f : 1.23f);
            for (int i = 0; i < 5; i++)
            {
                float a = i * Tau / 5 + .32f;
                Arc(floor, lane, Vector3.forward, radius, radius * .64f, a, a + .65f, .022f, fade * .52f);
            }
        }
    }

    void StrikeMark(BattleUltimateScore score, Vector3 hit, Vector3 axis, Vector3 side,
        Vector3 depth, float size, float spread, float fade)
    {
        float reach = size * (.52f + .95f * spread);
        int count = score.strokes;
        for (int i = 0; i < count; i++)
        {
            float f = count == 1 ? 0 : i / (float)(count - 1) - .5f;
            Vector3 start = hit + axis * (.07f + spread * .28f) * size + side * f * .10f * size;
            Vector3 end = start + (axis * (1 - Mathf.Abs(f) * .48f) + side * f * .56f) * reach;
            switch (score.shape)
            {
                case BattleUltimateScore.Shape.Split:
                    Vector3 cut = Quaternion.AngleAxis(f * 72, depth) * axis;
                    Streak(start - cut * size * .26f, start + cut * reach, .039f, fade);
                    break;
                case BattleUltimateScore.Shape.Tracer:
                    Streak(start + axis * (i * .095f), end + side * .04f * i, .022f, fade);
                    break;
                case BattleUltimateScore.Shape.Lance:
                    Bolt(start, end, .045f * size, .027f, fade, i + 5);
                    break;
                case BattleUltimateScore.Shape.Fault:
                    Vector3 ground = new Vector3(hit.x, floorHeight + .032f, hit.z);
                    Vector3 ray = Quaternion.AngleAxis((f * 124 + score.entryYaw), Vector3.up) * Vector3.right;
                    Bolt(ground + ray * .09f, ground + ray * reach * 1.34f, .043f, .038f, fade, i + 7);
                    if (i == 0) Streak(start, end, .043f, fade);
                    break;
                default:
                    for (int j = 0; j < 21; j++)
                    {
                        float t = j / 20f;
                        Vector3 p = Vector3.Lerp(start, end, t);
                        float bend = Mathf.Sin(t * Mathf.PI);
                        if (score.shape == BattleUltimateScore.Shape.Crescent)
                            p += side * bend * reach * (.33f + f * .24f);
                        else
                        {
                            float angle = (t * (score.shape == BattleUltimateScore.Shape.Coil ? 1.22f : .54f) + f * .72f) * Tau;
                            p += (side * Mathf.Cos(angle) + depth * Mathf.Sin(angle)) * reach * bend * .20f;
                        }
                        path[j] = p;
                    }
                    Ribbon(21, .031f, fade);
                    break;
            }
        }
    }

    void Splinter(Vector3 p, Vector3 tail, Vector3 side, float width, float opacity)
    {
        int n = positions.Count;
        Color hot = Color.Lerp(tint, Color.white, .38f) * 1.6f;
        Color cool = tint * .32f;
        hot.a = opacity;
        cool.a = opacity;
        Vertex(p, hot);
        Vertex(p - tail * .72f + side * width, hot);
        Vertex(p - tail * 1.75f, cool);
        Vertex(p - tail * .77f - side * width * .65f, cool);
        indices.Add(n);
        indices.Add(n + 1);
        indices.Add(n + 2);
        indices.Add(n);
        indices.Add(n + 2);
        indices.Add(n + 3);

        void Vertex(Vector3 point, Color color)
        {
            positions.Add(local.MultiplyPoint3x4(point));
            uv.Add(new Vector2(0,-2));
            colors.Add(color);
        }
    }
}
