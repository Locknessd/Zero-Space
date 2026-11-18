using UnityEngine;
using UnityEngine.UI;

/// <summary>Resolution-independent status pictograms, paired with English labels and turn counts.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BomHudIcon : MaskableGraphic
{
    private string kind;

    public void SetKind(string value)
    {
        if (kind == value) return;
        kind = value;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        switch (kind)
        {
            case "HEAL":
            case "REVIVED":
            case "ANTI_HEAL":
                Box(mesh, -.15f, -.8f, .15f, .8f);
                Box(mesh, -.8f, -.15f, .8f, .15f);
                if (kind == "ANTI_HEAL") Slash(mesh);
                break;
            case "BLOCK":
            case "ARMOR_BREAK":
            case "ARMOR_PIERCE":
            case "SHIELD_BREAK":
            case "VULNERABILITY":
                Polygon(mesh, new Vector2(-.75f, .75f), new Vector2(.75f, .75f),
                    new Vector2(.6f, -.3f), new Vector2(0, -.9f), new Vector2(-.6f, -.3f));
                if (kind != "BLOCK") Slash(mesh);
                break;
            case "BLIND":
            case "MISS":
                Line(mesh, new Vector2(-.9f, 0), new Vector2(0, .5f));
                Line(mesh, new Vector2(0, .5f), new Vector2(.9f, 0));
                Line(mesh, new Vector2(-.9f, 0), new Vector2(0, -.5f));
                Line(mesh, new Vector2(0, -.5f), new Vector2(.9f, 0));
                Disc(mesh, Vector2.zero, .22f);
                Slash(mesh);
                break;
            case "BURN":
                Polygon(mesh, new Vector2(0, 1), new Vector2(.15f, .3f), new Vector2(.55f, .6f),
                    new Vector2(.8f, -.35f), new Vector2(.3f, -.85f), new Vector2(-.4f, -.85f),
                    new Vector2(-.8f, -.25f), new Vector2(-.4f, .5f));
                break;
            case "BLEED":
            case "POISON":
                Polygon(mesh, new Vector2(0, 1), new Vector2(.7f, -.15f), new Vector2(.55f, -.7f),
                    new Vector2(0, -.9f), new Vector2(-.55f, -.7f), new Vector2(-.7f, -.15f));
                if (kind == "POISON") Slash(mesh);
                break;
            case "WEAKEN":
                Box(mesh, -.12f, -.2f, .12f, .9f);
                Polygon(mesh, new Vector2(-.75f, -.1f), new Vector2(.75f, -.1f), new Vector2(0, -.9f));
                break;
            case "CRIT":
            case "CRITICAL_HIT":
            case "STUN":
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2 / 5 + Mathf.PI / 2;
                    Line(mesh, Vector2.zero, new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .85f, .27f);
                }
                break;
            default:
                Polygon(mesh, new Vector2(.2f, .95f), new Vector2(-.7f, -.1f), new Vector2(-.1f, -.1f),
                    new Vector2(-.2f, -.95f), new Vector2(.7f, .2f), new Vector2(.1f, .2f));
                break;
        }
    }

    private void Slash(VertexHelper mesh)
    {
        // A dark separator keeps a slash visible across a filled pictogram.
        Line(mesh, new Vector2(-.8f, -.85f), new Vector2(.8f, .85f), .36f, new Color(.1f, .02f, .025f));
        Line(mesh, new Vector2(-.8f, -.85f), new Vector2(.8f, .85f), .16f);
    }

    private void Box(VertexHelper mesh, float left, float bottom, float right, float top)
    {
        Polygon(mesh, new Vector2(left, bottom), new Vector2(left, top),
            new Vector2(right, top), new Vector2(right, bottom));
    }

    private void Disc(VertexHelper mesh, Vector2 center, float radius)
    {
        for (int i = 0; i < 12; i++)
        {
            float a = i * Mathf.PI / 6;
            float b = (i + 1) * Mathf.PI / 6;
            Polygon(mesh, center, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius);
        }
    }

    private void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width = .16f, Color? tint = null)
    {
        var normal = new Vector2(a.y - b.y, b.x - a.x).normalized * width * .5f;
        Draw(mesh, tint ?? color, a - normal, a + normal, b + normal, b - normal);
    }

    private void Polygon(VertexHelper mesh, params Vector2[] points) => Draw(mesh, color, points);

    private void Draw(VertexHelper mesh, Color tint, params Vector2[] points)
    {
        int start = mesh.currentVertCount;
        var rect = GetPixelAdjustedRect();
        foreach (var point in points)
        {
            var vertex = UIVertex.simpleVert;
            vertex.position = rect.center + Vector2.Scale(point, rect.size) * .5f;
            vertex.color = tint;
            mesh.AddVert(vertex);
        }
        for (int i = 2; i < points.Length; i++) mesh.AddTriangle(start, start + i - 1, start + i);
    }
}
