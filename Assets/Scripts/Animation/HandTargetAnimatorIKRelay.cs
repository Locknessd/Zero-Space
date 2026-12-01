using UnityEngine;

/// <summary>Unity sends OnAnimatorIK only to the GameObject containing the Animator.</summary>
[DisallowMultipleComponent]
[ExecuteAlways]
[RequireComponent(typeof(Animator))]
[AddComponentMenu("")]
public sealed class HandTargetAnimatorIKRelay : MonoBehaviour
{
    HandTargetRetargetController owner;
    Animator source;
    bool releasePending;

    public bool Bind(HandTargetRetargetController controller)
    {
        if (owner && owner != controller)
        {
            Debug.LogError("This Animator already has a HandTargetRetargetController.", this);
            return false;
        }
        source = GetComponent<Animator>();
        owner = controller;
        releasePending = false;
        enabled = true;
        return true;
    }

    public void Release(HandTargetRetargetController controller)
    {
        if (owner != controller)
            return;
        owner = null;
        releasePending = true;
    }

    void OnAnimatorIK(int layerIndex)
    {
        if (owner && owner.isActiveAndEnabled)
        {
            owner.ApplyAnimatorIK(source, layerIndex);
        }
        else if (releasePending && source && source.isHuman)
        {
            // Never call IK setters from OnDisable: Unity requires an actual IK callback.
            source.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
            source.SetIKRotationWeight(AvatarIKGoal.RightHand, 0f);
            source.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
        }
    }
}
