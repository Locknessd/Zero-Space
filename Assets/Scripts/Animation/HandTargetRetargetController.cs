using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Procedural right-hand override. Attach to a character root; a relay handles a child Animator.
/// Requires a valid Humanoid Avatar and IK Pass on ikLayerIndex (or playable IK enabled by the host).
/// This component does not play clips, change root motion, or modify animation assets.
/// </summary>
[DisallowMultipleComponent]
[AddComponentMenu("Animation/Hand Target Retarget Controller")]
public sealed partial class HandTargetRetargetController : MonoBehaviour
{
    [Header("Animator and anchor")]
    public Animator animator;
    public Transform pelvisAnchor;
    [Tooltip("Optional elbow guide. Leave empty to use the base pose's bend direction.")]
    public Transform elbowHint;
    [Min(0)] public int ikLayerIndex;
    [Tooltip("Optional: apply only while this clip contributes to the selected Animator layer.")]
    public AnimationClip baseClipFilter;

    [Header("Stroke in anchor local Y (local-space units)")]
    public float minStrokeOffset = -0.04f;
    public float maxStrokeOffset = 0.04f;
    [Min(0f)] public float frequency = 1f;
    [Tooltip("Position easing for each half-cycle; zero endpoint slopes give smooth reversals.")]
    public AnimationCurve strokeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [Min(0f)] public float positionSmoothTime = 0.035f;

    [Header("Wrist orientation")]
    [Tooltip("Pitch/yaw/roll relative to the anchor. Hand bone axes differ between Avatars.")]
    public Vector3 handRotationOffset = new Vector3(90f, 0f, 0f);
    [Range(0f, 30f)] public float wristFlexAngle = 3f;
    [Range(0f, 1f)] public float rotationWeight = 1f;

    [Header("Blend")]
    [Range(0f, 1f)] public float blendWeight = 1f;
    [Min(0f)] public float blendSmoothTime = 0.15f;

    public Vector3 TargetPosition { get; private set; }
    public Quaternion TargetRotation { get; private set; } = Quaternion.identity;
    public float CurrentBlend { get; private set; }
    public int IKCallbackCount { get; private set; }
    public float LastAppliedWeight { get; private set; }

    readonly List<AnimatorClipInfo> currentClips = new List<AnimatorClipInfo>(8);
    readonly List<AnimatorClipInfo> nextClips = new List<AnimatorClipInfo>(8);
    HandTargetAnimatorIKRelay relay;
    Animator boundAnimator;
    Avatar boundAvatar;
    float phase;
    float blendVelocity;
    Vector3 localPosition;
    Vector3 localVelocity;
    bool hasPosition;
    bool warnedAboutIK;
    float callbackWait;

    void OnEnable()
    {
        ResetMotion();
        if (Application.isPlaying)
            RebindAnimator();
    }

    public bool RebindAnimator()
    {
        if (relay)
            relay.Release(this);
        if (!animator)
            animator = GetComponentInChildren<Animator>(true);
        if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.avatar.isHuman)
        {
            Debug.LogWarning("Hand target requires an Animator with a valid Humanoid Avatar.", this);
            enabled = false;
            return false;
        }
        relay = animator.GetComponent<HandTargetAnimatorIKRelay>();
        if (!relay)
            relay = animator.gameObject.AddComponent<HandTargetAnimatorIKRelay>();
        if (!relay.Bind(this))
        {
            enabled = false;
            return false;
        }
        boundAnimator = animator;
        boundAvatar = animator.avatar;
        CacheGripBones();
        return true;
    }

    [ContextMenu("Reset Motion")]
    public void ResetMotion()
    {
        phase = 0f;
        CurrentBlend = 0f;
        blendVelocity = 0f;
        localVelocity = Vector3.zero;
        hasPosition = false;
        IKCallbackCount = 0;
        LastAppliedWeight = 0f;
        callbackWait = 0f;
        warnedAboutIK = false;
    }

    void Update()
    {
        if (boundAnimator != animator || (animator && boundAvatar != animator.avatar))
            RebindAnimator();
        // Follow the Animator's clock choice without changing game/animation timing.
        float delta = animator && animator.updateMode == AnimatorUpdateMode.UnscaledTime
            ? Time.unscaledDeltaTime : Time.deltaTime;
        if (!animator || animator.updateMode != AnimatorUpdateMode.Fixed)
            AdvanceMotion(delta);
        if (IKCallbackCount == 0 && blendWeight > 0f && pelvisAnchor && animator && animator.enabled)
        {
            callbackWait += Time.unscaledDeltaTime;
            if (!warnedAboutIK && callbackWait > 1f)
            {
                warnedAboutIK = true;
                Debug.LogWarning("No hand IK callback: enable IK Pass on the selected Animator layer. " +
                    "Manual Playables must request SetApplyPlayableIK(true).", this);
            }
        }
    }

    void FixedUpdate()
    {
        if (animator && animator.updateMode == AnimatorUpdateMode.Fixed)
            AdvanceMotion(Time.fixedDeltaTime);
    }

    void AdvanceMotion(float delta)
    {
        float frameDelta = Mathf.Max(0f, delta);
        if (frameDelta <= 0f)
            return;
        phase = Mathf.Repeat(phase + frameDelta * Mathf.Max(0f, frequency), 1f);
        CurrentBlend = blendSmoothTime <= 0f ? Mathf.Clamp01(blendWeight)
            : Mathf.SmoothDamp(CurrentBlend, Mathf.Clamp01(blendWeight), ref blendVelocity,
                blendSmoothTime, Mathf.Infinity, frameDelta);
        Vector3 desired = Vector3.up * HandTargetStroke.Offset(phase,
            minStrokeOffset, maxStrokeOffset, strokeCurve);
        // Advance smoothing once per host frame, even if several IK passes evaluate the Animator.
        localPosition = !hasPosition || positionSmoothTime <= 0f ? desired
            : Vector3.SmoothDamp(localPosition, desired, ref localVelocity,
                positionSmoothTime, Mathf.Infinity, frameDelta);
        localPosition.y = Mathf.Clamp(localPosition.y, minStrokeOffset, maxStrokeOffset);
        hasPosition = true;
    }

    // Called exclusively by the Animator relay, inside Unity's IK pass.
    internal void ApplyAnimatorIK(Animator source, int layerIndex)
    {
        if (source != boundAnimator || layerIndex != ikLayerIndex)
            return;
        IKCallbackCount++;
        float weight = pelvisAnchor ? CurrentBlend * ClipContribution(source, layerIndex) : 0f;
        LastAppliedWeight = weight;
        source.SetIKPositionWeight(AvatarIKGoal.RightHand, weight);
        source.SetIKRotationWeight(AvatarIKGoal.RightHand, weight * rotationWeight);
        source.SetIKHintPositionWeight(AvatarIKHint.RightElbow, elbowHint ? weight : 0f);
        if (elbowHint)
            source.SetIKHintPosition(AvatarIKHint.RightElbow, elbowHint.position);
        if (!pelvisAnchor || weight <= 0f)
            return;
        float offset = HandTargetStroke.Offset(phase, minStrokeOffset, maxStrokeOffset, strokeCurve);
        Vector3 desired = Vector3.up * offset;
        if (!hasPosition)
        {
            localPosition = desired;
            hasPosition = true;
        }
        // Transform after the base animation evaluated so the target follows the current pelvis pose.
        TargetPosition = pelvisAnchor.TransformPoint(localPosition);
        TargetRotation = HandTargetStroke.WorldRotation(pelvisAnchor, handRotationOffset, phase, wristFlexAngle);
        source.SetIKPosition(AvatarIKGoal.RightHand, TargetPosition);
        source.SetIKRotation(AvatarIKGoal.RightHand, TargetRotation);
        ApplyGripPose(source, weight);
    }

    float ClipContribution(Animator source, int layerIndex)
    {
        if (!baseClipFilter)
            return 1f;
        source.GetCurrentAnimatorClipInfo(layerIndex, currentClips);
        float weight = SumClipWeights(currentClips);
        if (source.IsInTransition(layerIndex))
        {
            source.GetNextAnimatorClipInfo(layerIndex, nextClips);
            weight += SumClipWeights(nextClips);
        }
        return Mathf.Clamp01(weight);
    }

    float SumClipWeights(List<AnimatorClipInfo> clips)
    {
        float weight = 0f;
        for (int i = 0; i < clips.Count; i++)
        {
            if (clips[i].clip == baseClipFilter)
                weight += clips[i].weight;
        }
        return weight;
    }

    void OnDisable()
    {
        if (relay)
            relay.Release(this);
        boundAnimator = null;
        boundAvatar = null;
    }

    void OnDestroy()
    {
        if (relay)
            relay.Release(this);
    }

    void OnValidate()
    {
        minStrokeOffset = float.IsFinite(minStrokeOffset) ? minStrokeOffset : -0.04f;
        maxStrokeOffset = float.IsFinite(maxStrokeOffset) ? maxStrokeOffset : 0.04f;
        if (maxStrokeOffset < minStrokeOffset)
            maxStrokeOffset = minStrokeOffset;
        frequency = float.IsFinite(frequency) ? Mathf.Max(0f, frequency) : 1f;
        positionSmoothTime = Mathf.Max(0f, positionSmoothTime);
        blendSmoothTime = Mathf.Max(0f, blendSmoothTime);
        blendWeight = Mathf.Clamp01(blendWeight);
        rotationWeight = Mathf.Clamp01(rotationWeight);
        ikLayerIndex = Mathf.Max(0, ikLayerIndex);
        gripCacheDirty = true;
    }

    void OnDrawGizmosSelected()
    {
        if (!pelvisAnchor)
            return;
        Vector3 start = HandTargetStroke.WorldPosition(pelvisAnchor, minStrokeOffset);
        Vector3 end = HandTargetStroke.WorldPosition(pelvisAnchor, maxStrokeOffset);
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(start, end);
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(start, 0.015f);
        Gizmos.color = new Color(1f, 0.55f, 0f);
        Gizmos.DrawWireSphere(end, 0.015f);
        Gizmos.color = Color.white;
        Gizmos.DrawLine(pelvisAnchor.position, pelvisAnchor.position + pelvisAnchor.up * 0.12f);
        if (Application.isPlaying && hasPosition && LastAppliedWeight > 0f)
        {
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(TargetPosition, 0.009f);
        }
    }
}
