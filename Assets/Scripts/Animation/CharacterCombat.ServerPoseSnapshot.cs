using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class CharacterCombat
{
    /// <summary>Exact visible pose, including source-retargeted root travel, bone offsets and floor lift.</summary>
    private sealed class ServerDownPose
    {
        private readonly Transform root;
        private readonly Avatar avatar;
        private readonly Vector3 rootPosition, rootScale;
        private readonly Quaternion rootRotation;
        private readonly Transform[] bones;
        private readonly Vector3[] positions, scales;
        private readonly Quaternion[] rotations;
        public bool IsDown { get; }

        public ServerDownPose(Animator source)
        {
            root = source.transform;
            avatar = source.avatar;
            rootPosition = root.position;
            rootRotation = root.rotation;
            rootScale = root.localScale;
            var hips = source.GetBoneTransform(HumanBodyBones.Hips);
            var chest = source.GetBoneTransform(HumanBodyBones.UpperChest) ??
                source.GetBoneTransform(HumanBodyBones.Chest) ?? source.GetBoneTransform(HumanBodyBones.Spine);
            Vector3 torso = hips && chest ? chest.position - hips.position : Vector3.up;
            IsDown = torso.sqrMagnitude > .000001f && Mathf.Abs(Vector3.Dot(torso.normalized, Vector3.up)) <= .75f;
            var stable = new HashSet<Transform>();
            for (int i = 0; i < (int)HumanBodyBones.LastBone; i++)
                AddAncestors(source.GetBoneTransform((HumanBodyBones)i), stable);
            var humanoidHierarchy = new HashSet<Transform>(stable);
            foreach (var skin in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (skin.rootBone && humanoidHierarchy.Contains(skin.rootBone))
                    foreach (var bone in skin.bones) AddAncestors(bone, stable);
            bones = source.GetComponentsInChildren<Transform>(true).Where(stable.Contains).ToArray();
            positions = new Vector3[bones.Length];
            rotations = new Quaternion[bones.Length];
            scales = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++)
            {
                positions[i] = bones[i].localPosition;
                rotations[i] = bones[i].localRotation;
                scales[i] = bones[i].localScale;
            }
        }

        private void AddAncestors(Transform bone, HashSet<Transform> selected)
        {
            while (bone && (bone == root || bone.IsChildOf(root)))
            {
                selected.Add(bone);
                if (bone == root) break;
                bone = bone.parent;
            }
        }

        public bool ValidFor(Animator target)
        {
            if (!target || target.transform != root || target.avatar != avatar) return false;
            foreach (var bone in bones) if (!bone) return false;
            return true;
        }

        public void Apply()
        {
            root.SetPositionAndRotation(rootPosition, rootRotation);
            root.localScale = rootScale;
            for (int i = 0; i < bones.Length; i++)
            {
                if (!bones[i] || bones[i] == root) continue;
                bones[i].SetLocalPositionAndRotation(positions[i], rotations[i]);
                bones[i].localScale = scales[i];
            }
        }
    }
}
