using UnityEngine;

/// <summary>Allocation-free, one-cycle outbound/return stroke in the anchor's local space.</summary>
public static class HandTargetStroke
{
    public static float Offset(float phase, float minimum, float maximum, AnimationCurve easing)
    {
        float triangle = 1f - Mathf.Abs(Mathf.Repeat(phase, 1f) * 2f - 1f);
        float progress = easing == null || easing.length < 2 ? Mathf.SmoothStep(0f, 1f, triangle)
            : Mathf.Clamp01(easing.Evaluate(triangle));
        return Mathf.Lerp(minimum, maximum, progress);
    }

    public static Vector3 WorldPosition(Transform anchor, float offset)
    {
        return anchor.TransformPoint(Vector3.up * offset);
    }

    public static Quaternion WorldRotation(Transform anchor, Vector3 eulerOffset, float phase, float wristFlex)
    {
        // Anchor X is perpendicular to the stroke axis, independent of an Avatar's hand bone axes.
        float pitch = Mathf.Sin(Mathf.Repeat(phase, 1f) * Mathf.PI * 2f) * wristFlex;
        return anchor.rotation * Quaternion.AngleAxis(pitch, Vector3.right) * Quaternion.Euler(eulerOffset);
    }
}
