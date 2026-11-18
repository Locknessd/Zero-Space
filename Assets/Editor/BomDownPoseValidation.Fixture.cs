using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static partial class BomDownPoseValidation
{
    private sealed class PoseFixture : IDisposable
    {
        private readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        public readonly CharacterCombat Source, Target;

        public PoseFixture(CharacterCombat source, CharacterCombat target)
        {
            try
            {
                Source = Clone(source);
                Target = Clone(target);
            }
            catch
            {
                if (Source) UnityEngine.Object.DestroyImmediate(Source.gameObject);
                preview.Cleanup();
                throw;
            }
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "KO probe floor";
            floor.transform.position = new Vector3(0, -.01f, 0);
            floor.transform.localScale = new Vector3(14, .02f, 14);
            preview.AddSingleGO(floor);
            preview.camera.orthographic = true;
            preview.camera.orthographicSize = 1.35f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor;
            preview.camera.backgroundColor = new Color(.12f, .14f, .18f);
            preview.lights[0].intensity = 1.2f;
            preview.lights[0].transform.rotation = Quaternion.Euler(45, 30, 0);
            preview.lights[1].intensity = .8f;
        }

        private CharacterCombat Clone(CharacterCombat original)
        {
            var clone = UnityEngine.Object.Instantiate(original.gameObject);
            clone.name = original.name;
            preview.AddSingleGO(clone);
            foreach (var behaviour in clone.GetComponentsInChildren<MonoBehaviour>(true))
                if (!(behaviour is CharacterCombat)) behaviour.enabled = false;
            var fighter = clone.GetComponent<CharacterCombat>();
            fighter.battleSfx = null;
            fighter.battleVfx = null;
            fighter.Animator.enabled = true;
            Check(fighter.Initialize(), "Could not initialize isolated avatar.");
            fighter.Animator.speed = 1;
            fighter.ResetCombat();
            return fighter;
        }

        public void Render(string label)
        {
            var hips = Target.Animator.GetBoneTransform(HumanBodyBones.Hips).position;
            preview.camera.transform.position = hips + new Vector3(0, .9f, -6);
            preview.camera.transform.LookAt(hips + Vector3.up * .1f);
            preview.BeginStaticPreview(new Rect(0, 0, 768, 512));
            preview.Render(true);
            var image = preview.EndStaticPreview();
            foreach (char invalid in Path.GetInvalidFileNameChars()) label = label.Replace(invalid, '_');
            File.WriteAllBytes(Output + "/" + label + ".png", image.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(image);
        }

        public void Dispose()
        {
            if (Source) UnityEngine.Object.DestroyImmediate(Source.gameObject);
            if (Target) UnityEngine.Object.DestroyImmediate(Target.gameObject);
            preview.Cleanup();
        }
    }

    private static float SkinMinimum(CharacterCombat fighter)
    {
        float min = float.PositiveInfinity;
        var baked = new Mesh();
        var points = new List<Vector3>();
        try
        {
            foreach (var skin in fighter.Animator.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (!skin.enabled || !skin.gameObject.activeInHierarchy || !skin.sharedMesh) continue;
                baked.Clear();
                skin.BakeMesh(baked);
                baked.GetVertices(points);
                foreach (var point in points) min = Mathf.Min(min, skin.transform.TransformPoint(point).y);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(baked); }
        Check(float.IsFinite(min), "No evaluated skin vertices for " + fighter.name);
        return min;
    }
}
