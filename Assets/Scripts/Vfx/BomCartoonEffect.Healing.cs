using UnityEngine;

public sealed partial class BomCartoonEffect
{
    private void CreateCross()
    {
        var shader = Resources.Load<Shader>("Bom/BomHealingSymbol");
        if (!shader) return;
        cross = new GameObject("Healing medical cross", typeof(MeshFilter), typeof(MeshRenderer)).transform;
        cross.SetParent(Root.transform, false);
        // One star-shaped polygon: no overlapping quads and no additive double brightness in the centre.
        var outline = new[] {
            new Vector2(-.13f, .45f), new Vector2(.13f, .45f), new Vector2(.13f, .13f),
            new Vector2(.45f, .13f), new Vector2(.45f, -.13f), new Vector2(.13f, -.13f),
            new Vector2(.13f, -.45f), new Vector2(-.13f, -.45f), new Vector2(-.13f, -.13f),
            new Vector2(-.45f, -.13f), new Vector2(-.45f, .13f), new Vector2(-.13f, .13f)
        };
        var vertices = new Vector3[outline.Length + 1];
        var triangles = new int[outline.Length * 3];
        for (int i = 0; i < outline.Length; i++)
        {
            vertices[i + 1] = outline[i];
            triangles[i * 3] = 0;
            triangles[i * 3 + 1] = i + 1;
            triangles[i * 3 + 2] = (i + 1) % outline.Length + 1;
        }
        crossMesh = new Mesh { name = "BOM non-overlapping heal cross" };
        crossMesh.vertices = vertices;
        crossMesh.triangles = triangles;
        crossMesh.RecalculateBounds();
        cross.GetComponent<MeshFilter>().sharedMesh = crossMesh;
        crossMaterial = new Material(shader) { name = "BOM healing symbol" };
        crossMaterial.SetColor("_Tint", new Color(.2f, 1, .45f, 1));
        var renderer = cross.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = crossMaterial;
        renderer.sortingOrder = 10;
    }
}
