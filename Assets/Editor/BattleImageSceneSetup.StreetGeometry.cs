using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class BattleImageSceneSetup
{
    const float StreetTextureHeight = .8f;

    static void BuildStreetGeometry(StreetBattleStage stage)
    {
        Directory.CreateDirectory(StreetAssets);
        AssetDatabase.Refresh();
        var camera = stage.battleCamera;
        float curbViewport = .5f + (.35f - .5f) / StreetTextureHeight;
        Vector3 curb = GroundAtViewport(camera, curbViewport, stage.referenceFocus.y);
        Vector3 front = GroundAtViewport(camera, -.35f, stage.referenceFocus.y);
        stage.backWallZ = curb.z;
        stage.frontZ = front.z;
        float depth = camera.transform.InverseTransformPoint(curb).z;
        float tangent = Mathf.Tan(camera.fieldOfView * .5f * Mathf.Deg2Rad);
        float imageAspect = (float)stage.texture.width / stage.texture.height;
        stage.streetWidth = depth * 2f * tangent * imageAspect / StreetTextureHeight;
        float margin = depth * tangent * (16f / 9f) + 1.5f;
        stage.horizontalLimits = new Vector2(stage.referenceFocus.x - stage.streetWidth * .5f + margin,
            stage.referenceFocus.x + stage.streetWidth * .5f - margin);
        stage.depthLimits = new Vector2(curb.z + 1f, Mathf.Min(front.z - 1.2f, stage.referenceFocus.z + .5f));
        var vertices = new List<Vector3>();
        var uv = new List<Vector2>();
        var triangles = new List<int>();
        float left = stage.referenceFocus.x - stage.streetWidth * .5f;
        float right = stage.referenceFocus.x + stage.streetWidth * .5f;
        var topRay = camera.ViewportPointToRay(new Vector3(.5f, 1.35f, 0f));
        float topHeight = topRay.origin.y + topRay.direction.y *
            ((curb.z - topRay.origin.z) / topRay.direction.z);
        AddStrip(false, 40);
        AddStrip(true, 24);

        var mesh = new Mesh { name = "Static street panorama - ground and buildings" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        string meshPath = StreetAssets + "/StreetGeometry.asset";
        var saved = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        if (saved)
        {
            saved.Clear();
            saved.SetVertices(vertices);
            saved.SetUVs(0, uv);
            saved.SetTriangles(triangles, 0);
            saved.RecalculateNormals();
            saved.RecalculateBounds();
            EditorUtility.SetDirty(saved);
            Object.DestroyImmediate(mesh);
        }
        else
        {
            AssetDatabase.CreateAsset(mesh, meshPath);
            saved = mesh;
        }
        string materialPath = StreetAssets + "/StreetPanorama.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (!material)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.SetTexture("_BaseMap", stage.texture);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Cull", 0f);
        EditorUtility.SetDirty(material);
        if (!stage.panorama)
        {
            var surface = new GameObject("World-fixed street image", typeof(MeshFilter), typeof(MeshRenderer));
            surface.transform.SetParent(stage.transform, false);
            stage.panorama = surface.GetComponent<MeshFilter>();
        }
        stage.panorama.sharedMesh = saved;
        var renderer = stage.panorama.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;

        void AddStrip(bool wall, int rows)
        {
            int first = vertices.Count;
            for (int row = 0; row <= rows; row++)
            {
                float fraction = (float)row / rows;
                float y = wall ? Mathf.Lerp(stage.referenceFocus.y, topHeight, fraction) : stage.referenceFocus.y;
                float z = wall ? curb.z : Mathf.Lerp(front.z, curb.z, fraction);
                foreach (float x in new[] { left, right })
                {
                    Vector3 world = new Vector3(x, y, z);
                    vertices.Add(stage.transform.InverseTransformPoint(world));
                    Vector3 view = camera.transform.InverseTransformPoint(world);
                    uv.Add(new Vector2(.5f + Vector3.Dot(world - stage.referenceFocus, camera.transform.right) /
                        stage.streetWidth, .5f + view.y / (2f * view.z * tangent) * StreetTextureHeight));
                }
                if (row == 0)
                    continue;
                int a = first + (row - 1) * 2;
                triangles.AddRange(new[] { a, a + 2, a + 1, a + 1, a + 2, a + 3 });
            }
        }
    }

    static Vector3 GroundAtViewport(Camera camera, float y, float height)
    {
        Ray ray = camera.ViewportPointToRay(new Vector3(.5f, y, 0f));
        float distance = (height - ray.origin.y) / ray.direction.y;
        Require(distance > 0f, "The panorama's street line must be below the camera horizon.");
        return ray.GetPoint(distance);
    }
}
