using FrankRetarget;
using UnityEngine;

public sealed partial class BattleUltimate
{
    Transform spine, head, leftArm, rightArm;

    Transform swingAnchor;
    Vector3 swingLocal;
    float swingUntil;
    bool swingBlade;

    internal void StartSwing(Transform anchor, Vector3 point, Vector3 delta, float time, bool blade)
    {
        if (!anchor || energy == null) return;
        swingAnchor = anchor;
        swingLocal = anchor.InverseTransformPoint(point);
        swingBlade = blade;
        if (blade && pair.AttackerActor.TryGetSourceWeaponTip(out var tip, out _)) point = tip;
        swingUntil = time + .23f;
        energy.ClearSwing();
        energy.AppendSwing(point - delta, time - 1f / 30, blade ? .045f : .029f);
        energy.AppendSwing(point, time, blade ? .045f : .029f);
    }

    void SampleSwing(float time)
    {
        if (!swingAnchor || time > swingUntil) return;
        Vector3 point = swingAnchor.TransformPoint(swingLocal);
        if (swingBlade && pair.AttackerActor.TryGetSourceWeaponTip(out var tip, out _)) point = tip;
        energy.AppendSwing(point, time, swingBlade ? .045f : .029f);
    }

    void BindWindup(Animator animator)
    {
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        leftArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
    }

    // Wind the rib cage against the planted hips. Pin both grips to the sampled weapon
    // sockets and counterturn the gaze. The layer releases before the first measured strike.
    internal void PoseWindup(FrankBattlePairPlayback playback, FrankPoseRetarget pose)
    {
        if (!Directing(playback) || !spine || !pose || first < .08f) return;
        float u = playback.SampleTime / first;
        if (u <= 0 || u >= .79f) return;
        float weight = Ease(0, .36f, u) * (1 - Ease(.42f, .79f, u));
        FrankPoseRetarget.Limb left = null;
        FrankPoseRetarget.Limb right = null;
        foreach (var limb in pose.limbs)
        {
            if (limb.upper == leftArm) left = limb;
            if (limb.upper == rightArm) right = limb;
        }
        if (left == null || right == null) return;
        var leftGrip = new Pose(left.end.position, left.end.rotation);
        var rightGrip = new Pose(right.end.position, right.end.rotation);
        var gaze = head ? head.rotation : Quaternion.identity;
        var twist = Quaternion.AngleAxis(score.entryYaw * .53f * weight, Vector3.up);
        var lean = Quaternion.AngleAxis(facing * (5 + score.strokes) * weight, Vector3.forward);
        spine.rotation = lean * twist * spine.rotation;
        left.Solve(leftGrip.position);
        right.Solve(rightGrip.position);
        left.end.rotation = leftGrip.rotation;
        right.end.rotation = rightGrip.rotation;
        if (head) head.rotation = Quaternion.Slerp(head.rotation, gaze, .8f);
    }
}
