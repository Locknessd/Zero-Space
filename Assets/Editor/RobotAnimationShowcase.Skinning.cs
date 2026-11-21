using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class RobotAnimationShowcase
{
    internal sealed partial class Studio
    {
        private sealed class SkinPreview
        {
            public SkinnedMeshRenderer source;
            public Mesh mesh;
            public MeshRenderer proxy;
            public bool wasHidden;
        }

        private readonly List<SkinPreview> skins = new List<SkinPreview>();

        public void RegisterSkins(IEnumerable<SkinnedMeshRenderer> sources)
        {
            foreach (var source in sources)
            {
                var root = new GameObject("Frame-accurate offline skin: " + source.name);
                SceneManager.MoveGameObjectToScene(root, Scene);
                var mesh = new Mesh { name = "Reused offline skinning buffer" };
                mesh.MarkDynamic();
                root.AddComponent<MeshFilter>().sharedMesh = mesh;
                var proxy = root.AddComponent<MeshRenderer>();
                proxy.sharedMaterials = source.sharedMaterials;
                proxy.shadowCastingMode = source.shadowCastingMode;
                proxy.receiveShadows = source.receiveShadows;
                skins.Add(new SkinPreview {
                    source = source, mesh = mesh, proxy = proxy, wasHidden = source.forceRenderingOff
                });
                source.forceRenderingOff = true;
            }
        }

        private void BakeSkinning()
        {
            // Edit mode can cache GPU skinning across several manual Camera.Render calls.
            // Bake the current bones once per recorded frame, keeping rigid props and the
            // visible body at the same sampled timestamp. This is offline capture only.
            foreach (var skin in skins)
            {
                bool visible = skin.source && skin.source.enabled && skin.source.gameObject.activeInHierarchy;
                skin.proxy.enabled = visible;
                if (!visible) continue;
                skin.source.BakeMesh(skin.mesh, false);
                var source = skin.source.transform;
                skin.proxy.transform.SetPositionAndRotation(source.position, source.rotation);
                skin.proxy.transform.localScale = source.lossyScale;
            }
        }

        private void ReleaseSkinning()
        {
            foreach (var skin in skins)
            {
                if (skin.source) skin.source.forceRenderingOff = skin.wasHidden;
                if (skin.mesh) Object.DestroyImmediate(skin.mesh);
            }
            skins.Clear();
        }
    }
}
