using System;
using System.IO;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class RobotAnimationShowcase
{
    internal sealed partial class Studio : IDisposable
    {
        public readonly Scene Scene;
        public readonly Animator Character;
        public readonly Camera Camera;
        public readonly RenderTexture Target;
        public readonly Texture2D Pixels;
        private readonly Material robotMaterial, groundMaterial;

        public Studio(GameObject robot)
        {
            Scene = EditorSceneManager.NewPreviewScene();
            var model = Object.Instantiate(robot);
            SceneManager.MoveGameObjectToScene(model, Scene);
            model.name = "Default Robot Humanoid";
            Character = model.GetComponent<Animator>();
            Character.runtimeAnimatorController = null;
            Character.applyRootMotion = false;
            Character.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            model.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            robotMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            robotMaterial.name = "Showcase neutral alloy";
            robotMaterial.SetColor("_BaseColor", new Color(.65f, .7f, .76f));
            robotMaterial.SetFloat("_Metallic", .4f);
            robotMaterial.SetFloat("_Smoothness", .42f);
            foreach (var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => robotMaterial).ToArray();
                if (renderer is SkinnedMeshRenderer skin) skin.updateWhenOffscreen = true;
            }
            RegisterSkins(model.GetComponentsInChildren<SkinnedMeshRenderer>(true));
            var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
            SceneManager.MoveGameObjectToScene(floor, Scene);
            floor.name = "Neutral studio floor";
            floor.transform.localScale = Vector3.one * 5;
            groundMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            groundMaterial.SetColor("_BaseColor", new Color(.2f, .22f, .25f));
            floor.GetComponent<Renderer>().sharedMaterial = groundMaterial;
            var baseline = GameObject.CreatePrimitive(PrimitiveType.Cube);
            SceneManager.MoveGameObjectToScene(baseline, Scene);
            baseline.name = "Side-view ground reference";
            baseline.transform.position = new Vector3(-.5f, -.015f, 0);
            baseline.transform.localScale = new Vector3(.02f, .02f, 40);
            baseline.GetComponent<Renderer>().sharedMaterial = groundMaterial;
            Light("Key", Quaternion.Euler(35, -35, 0), Color.white, 1.8f, true);
            Light("Fill", Quaternion.Euler(25, 135, 0), new Color(.65f, .8f, 1), .7f, false);
            var cameraRoot = new GameObject("Strict side full-body camera");
            SceneManager.MoveGameObjectToScene(cameraRoot, Scene);
            Camera = cameraRoot.AddComponent<Camera>();
            Camera.scene = Scene;
            Camera.enabled = false;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(.09f, .11f, .14f);
            Camera.orthographic = true;
            Camera.aspect = Width / (float)Height;
            Camera.nearClipPlane = .05f;
            Camera.farClipPlane = 100;
            Target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
            Target.Create();
            Camera.targetTexture = Target;
            Pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        }

        private void Light(string name, Quaternion rotation, Color color, float strength, bool shadow)
        {
            var root = new GameObject(name);
            SceneManager.MoveGameObjectToScene(root, Scene);
            root.transform.rotation = rotation;
            var light = root.AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = strength;
            light.shadows = shadow ? LightShadows.Soft : LightShadows.None;
        }

        public void Frame(Bounds bounds)
        {
            float size = Mathf.Max(bounds.size.y * .64f, bounds.size.z / Camera.aspect * .64f, 1.45f);
            Camera.orthographicSize = size;
            var center = bounds.center;
            Camera.transform.SetPositionAndRotation(center + Vector3.right * 9,
                Quaternion.LookRotation(Vector3.left, Vector3.up));
        }

        public void Render(string png = null)
        {
            var previous = RenderTexture.active;
            try
            {
                BakeSkinning();
                Camera.Render();
                RenderTexture.active = Target;
                Pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0, false);
                if (png != null) File.WriteAllBytes(png, Pixels.EncodeToPNG());
            }
            finally { RenderTexture.active = previous; }
        }

        public void Dispose()
        {
            Camera.targetTexture = null;
            ReleaseSkinning();
            Target.Release();
            Object.DestroyImmediate(Target);
            Object.DestroyImmediate(Pixels);
            EditorSceneManager.ClosePreviewScene(Scene);
            Object.DestroyImmediate(robotMaterial);
            Object.DestroyImmediate(groundMaterial);
        }
    }
}
