using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class HandTargetRetargetController
{
    [Serializable]
    public sealed class FingerRotation
    {
        public HumanBodyBones bone;
        public Quaternion localRotation = Quaternion.identity;
        [NonSerialized] public Transform transform;
    }

    [Header("Optional authored cylindrical grip")]
    public bool applyGripPose = true;
    [Range(0f, 1f)] public float gripWeight = 1f;
    [Tooltip("Avatar-specific finger rotations; create a preset with the Editor test setup menu.")]
    public FingerRotation[] gripPose = Array.Empty<FingerRotation>();
    bool gripCacheDirty = true;

    public static bool IsRightFinger(HumanBodyBones bone)
    {
        return bone >= HumanBodyBones.RightThumbProximal && bone <= HumanBodyBones.RightLittleDistal;
    }

    void CacheGripBones()
    {
        if (gripPose == null)
            return;
        for (int i = 0; i < gripPose.Length; i++)
        {
            var finger = gripPose[i];
            if (finger != null)
                finger.transform = IsRightFinger(finger.bone) ? animator.GetBoneTransform(finger.bone) : null;
        }
        gripCacheDirty = false;
    }

    void ApplyGripPose(Animator source, float handWeight)
    {
        if (!applyGripPose || gripPose == null || gripWeight <= 0f)
            return;
        if (gripCacheDirty)
            CacheGripBones();
        float weight = handWeight * Mathf.Clamp01(gripWeight);
        for (int i = 0; i < gripPose.Length; i++)
        {
            var finger = gripPose[i];
            if (finger == null || !finger.transform)
                continue;
            source.SetBoneLocalRotation(finger.bone,
                Quaternion.Slerp(finger.transform.localRotation, finger.localRotation, weight));
        }
    }

    [ContextMenu("Capture Current Right Finger Pose")]
    public void CaptureGripPose()
    {
        if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
            return;
        var fingers = new List<FingerRotation>(15);
        for (int i = (int)HumanBodyBones.RightThumbProximal; i <= (int)HumanBodyBones.RightLittleDistal; i++)
        {
            var bone = (HumanBodyBones)i;
            Transform joint = animator.GetBoneTransform(bone);
            if (joint)
                fingers.Add(new FingerRotation { bone = bone, localRotation = joint.localRotation });
        }
        gripPose = fingers.ToArray();
        gripCacheDirty = true;
    }
}
