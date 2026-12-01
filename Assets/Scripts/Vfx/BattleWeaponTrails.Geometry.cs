using System;
using UnityEngine;

public sealed partial class BattleWeaponTrails
{
    bool ReadGeometry(Renderer renderer)
    {
        Mesh mesh = null;
        if (renderer is SkinnedMeshRenderer calibratedSkin && calibratedSkin.sharedMesh)
        {
            var calibrated = Calibration(calibratedSkin.sharedMesh);
            if (calibrated != null && calibrated.baseBones.Length > 0 && calibrated.tipBones.Length > 0)
            {
                if (!boneCache.TryGetValue(calibratedSkin, out var bones))
                {
                    bones = calibratedSkin.bones;
                    boneCache.Add(calibratedSkin, bones);
                }
                var inverse = renderer.transform.worldToLocalMatrix;
                geometry.Clear();
                geometry.Add(inverse.MultiplyPoint3x4(SkinPoint(calibrated.baseBones,bones)));
                geometry.Add(inverse.MultiplyPoint3x4(SkinPoint(calibrated.tipBones,bones)));
                return true;
            }
        }
        if (renderer is SkinnedMeshRenderer skin && skin.sharedMesh)
        {
            if (!scratch)
            {
                scratch = new Mesh { name = "Weapon trail sample", hideFlags = HideFlags.HideAndDontSave };
                scratch.MarkDynamic();
            }
            skin.BakeMesh(scratch, true);
            mesh = scratch;
        }
        else
        {
            var filter = renderer.GetComponent<MeshFilter>();
            if (filter) mesh = filter.sharedMesh;
            var calibrated = Calibration(mesh);
            if (calibrated != null)
            {
                geometry.Clear();
                geometry.Add(calibrated.bladeBase);
                geometry.Add(calibrated.bladeTip);
                return true;
            }
        }
        geometry.Clear();
        if (!mesh || !mesh.isReadable) return false;
        mesh.GetVertices(geometry);
        return geometry.Count > 0;
    }

    StaticBlade Calibration(Mesh mesh)
    {
        if (!mesh) return null;
        if (calibrationCache.TryGetValue(mesh, out var found)) return found;
        foreach (var entry in staticBlades ?? Array.Empty<StaticBlade>())
            if (entry != null && entry.mesh == mesh)
            {
                found = entry;
                break;
            }
        calibrationCache.Add(mesh, found);
        return found;
    }

    static Vector3 SkinPoint(BonePoint[] samples, Transform[] bones)
    {
        Vector3 point = Vector3.zero;
        foreach (var sample in samples)
            if (sample.bone >= 0 && sample.bone < bones.Length && bones[sample.bone])
                point += bones[sample.bone].TransformPoint(sample.point) * sample.weight;
        return point;
    }

    Vector3 Grip(Renderer renderer)
    {
        var animator = attacker ? attacker.Animator : null;
        if (!animator || !animator.isHuman) return renderer.bounds.center;
        var left = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        var right = animator.GetBoneTransform(HumanBodyBones.RightHand);
        Vector3 center = renderer.transform.TransformPoint(geometry[0]);
        if (!left) return right ? right.position : center;
        if (!right) return left.position;
        return (left.position - center).sqrMagnitude < (right.position - center).sqrMagnitude
            ? left.position : right.position;
    }

    Vector3 WorldTip(Renderer renderer)
    {
        Vector3 grip = Grip(renderer), point = grip;
        float distance = -1;
        var matrix = renderer.transform.localToWorldMatrix;
        foreach (var vertex in geometry)
        {
            Vector3 world = matrix.MultiplyPoint3x4(vertex);
            float d = (world - grip).sqrMagnitude;
            if (d > distance)
            {
                distance = d;
                point = world;
            }
        }
        return point;
    }

    void ChooseEndpoints(Strip strip)
    {
        Vector3 grip = Grip(strip.source);
        var matrix = strip.source.transform.localToWorldMatrix;
        float near = float.PositiveInfinity, far = -1;
        for (int i = 0; i < geometry.Count; i++)
        {
            float distance = (matrix.MultiplyPoint3x4(geometry[i]) - grip).sqrMagnitude;
            if (distance < near)
            {
                near = distance;
                strip.baseIndex = i;
            }
            if (distance > far)
            {
                far = distance;
                strip.tipIndex = i;
            }
        }
    }

}
