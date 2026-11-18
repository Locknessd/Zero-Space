using UnityEngine;
using UnityEngine.UI;

/// <summary>Small vertex-colour glow for the fuse tip; no textures, lights or bloom requirement.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class BomHudGlow : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var rect = GetPixelAdjustedRect();
        var center = rect.center;
        float radius = Mathf.Min(rect.width, rect.height) * .5f;
        Add(mesh, center, Color.white);
        const int segments = 24;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i * Mathf.PI * 2 / segments;
            var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Add(mesh, center + direction * radius * .15f, color);
            Add(mesh, center + direction * radius, new Color(color.r, color.g, color.b, 0));
            if (i == 0) continue;
            int v = 1 + i * 2;
            mesh.AddTriangle(0, v - 2, v);
            mesh.AddTriangle(v - 2, v - 1, v);
            mesh.AddTriangle(v, v - 1, v + 1);
        }
    }

    private static void Add(VertexHelper mesh, Vector2 position, Color tint)
    {
        var vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = tint;
        mesh.AddVert(vertex);
    }
}
