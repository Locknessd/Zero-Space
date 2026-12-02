using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class DuelGauge : MaskableGraphic
{
    public bool energy;
    public bool reverse;
    float level = -1;
    float echo;
    float pulse;

    public void Set(float amount, float delayed, float light)
    {
        if (Mathf.Approximately(level, amount) && Mathf.Approximately(echo, delayed) &&
            Mathf.Abs(pulse - light) < .003f) return;
        level = amount;
        echo = delayed;
        pulse = light;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Rect r = GetPixelAdjustedRect();
        Add(mesh, r.xMin, r.yMin, 0, 0);
        Add(mesh, r.xMin, r.yMax, 0, 1);
        Add(mesh, r.xMax, r.yMax, 1, 1);
        Add(mesh, r.xMax, r.yMin, 1, 0);
        mesh.AddTriangle(0, 1, 2);
        mesh.AddTriangle(2, 3, 0);
    }

    void Add(VertexHelper mesh, float x, float y, float u, float v)
    {
        var vertex = UIVertex.simpleVert;
        vertex.position = new Vector3(x, y);
        vertex.color = color;
        vertex.uv0 = new Vector4(reverse ? 1 - u : u, v, 0, 0);
        vertex.uv1 = new Vector4(level, echo, energy ? 1 : 0, pulse);
        mesh.AddVert(vertex);
    }
}
