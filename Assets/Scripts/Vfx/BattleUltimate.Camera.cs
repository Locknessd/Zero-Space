using System.Collections.Generic;
using FrankRetarget;
using UnityEngine;

public sealed partial class BattleUltimate
{
    Transform victimLeftShoulder, victimRightShoulder, victimHips;
    float reactionYaw, reactionElevation;

    // Evaluate a small set of views on the authored contact pose. Lock the result
    // for the reaction so crossing hands and moving heads cannot make the camera hunt.
    void SetReactionView()
    {
        float preferred = -facing * (20 + score.finishYaw * .48f);
        reactionYaw = preferred;
        reactionElevation = score.elevation;
        if (!victimHead || !victim || !chest) return;
        Vector3 face = victimHead.position;
        Vector3 gaze = Vector3.zero;
        if (victimLeftShoulder && victimRightShoulder && victimHips)
        {
            Vector3 shoulders = victimRightShoulder.position - victimLeftShoulder.position;
            gaze = Vector3.Cross(shoulders, victim.position - victimHips.position).normalized;
        }
        float best = float.NegativeInfinity;
        TryView(preferred, score.elevation, 0);
        TryView(-preferred, score.elevation + 5, .13f);
        TryView(-facing * 52, 20, .17f);
        TryView(facing * 50, 25, .23f);

        void TryView(float yaw, float pitch, float penalty)
        {
            Vector3 eye = Quaternion.Euler(-pitch, yaw, 0) * Vector3.forward;
            float value = .55f * Vector3.Dot(eye, gaze) - penalty;
            value -= Obstruction(chest, .34f) + Obstruction(head, .25f) + Obstruction(hand, .15f);
            value -= Obstruction(victimHips, .29f);
            if (value <= best) return;
            best = value;
            reactionYaw = yaw;
            reactionElevation = pitch;

            float Obstruction(Transform bone, float radius)
            {
                if (!bone) return 0;
                Vector3 delta = bone.position - face;
                float depth = Vector3.Dot(delta, eye);
                if (depth <= 0) return 0;
                float separation = (delta - eye * depth).magnitude;
                return 1.8f * (1 - Mathf.SmoothStep(0, 1, separation / radius)) * Mathf.Clamp01(depth / .15f);
            }
        }
    }

    internal bool ReturningToWide => released && pair.SampleTime > finish + .09f;

    internal FrankCameraLibrary.Frame Shot(Vector3 center, List<Vector3> points, out int shot)
    {
        float t = pair.SampleTime;
        float reveal = Mathf.Min(.55f, first * .60f);
        shot = released ? 2 : t < reveal ? 0 : 1;
        Vector3 a = chest ? chest.position : center;
        Vector3 b = victim ? victim.position : center;
        Vector3 eyes = head ? head.position : a + Vector3.up * .3f;
        Vector3 opponentEyes = victimHead ? victimHead.position : b + Vector3.up * .3f;
        float back = released ? Recovery(t) : 0;
        // A short actor insert, a two-shot on the same side of the axis, then a reverse
        // three-quarter on the precise contact. Frame bodies independently of distant particle/prop bounds.
        points.Clear();
        Vector3 focus;
        float yaw, elevation, distance, lens;
        if (shot == 0)
        {
            focus = Vector3.Lerp(a, eyes, .54f) + Vector3.right * facing * .11f;
            Include(eyes, .17f);
            Include(a, .16f);
            if (hand) Include(Vector3.MoveTowards(a, hand.position, .65f), .07f);
            float u = Ease(0, reveal, t);
            yaw = facing * (score.entryYaw + 12 * Mathf.Sign(score.entryYaw));
            elevation = -3 + 3 * u;
            distance = Mathf.Lerp(2.75f, 2.42f, u);
            lens = 33;
        }
        else if (shot == 1)
        {
            Include(eyes, .20f);
            Include(opponentEyes, .20f);
            Include(a - Vector3.up * .48f, .14f);
            Include(b - Vector3.up * .48f, .14f);
            if (hand) Include(hand.position, .12f);
            focus = Vector3.Lerp((a + b) * .5f, (eyes + opponentEyes) * .5f, .20f);
            yaw = facing * Mathf.Lerp(score.entryYaw * .50f, score.entryYaw * .22f, Ease(reveal, finish, t));
            elevation = 5;
            distance = 3.9f;
            lens = 37;
        }
        else
        {
            // Hold the cut on a stable world-space contact while the defender recoils.
            Vector3 reaction = Vector3.Lerp(Vector3.Lerp(b, opponentEyes, .46f), impact, .26f);
            Vector3 partner = Vector3.MoveTowards(reaction, a, .90f);
            focus = Vector3.Lerp(Vector3.Lerp(reaction, partner, .18f), center, back);
            Include(opponentEyes, .17f);
            Include(Vector3.Lerp(impact, b, back), .14f * (1 - back));
            Include(b, .15f);
            Include(Vector3.Lerp(Vector3.MoveTowards(reaction, eyes, 1.02f), eyes, back), .16f);
            Include(Vector3.Lerp(b, b - Vector3.up * .65f, back), .10f);
            yaw = reactionYaw * (1 - back);
            elevation = Mathf.Lerp(reactionElevation, 7, back);
            distance = Mathf.Lerp(3.24f, 5, back);
            lens = Mathf.Lerp(32, 42, back);
        }
        Vector3 offset = Quaternion.Euler(-elevation, yaw, 0) * Vector3.forward * distance;
        return new FrankCameraLibrary.Frame { focus = focus, position = focus + offset, fov = lens };

        void Include(Vector3 point, float margin)
        {
            points.Add(point + Vector3.up * margin);
            points.Add(point - Vector3.up * margin);
            points.Add(point + Vector3.right * margin);
            points.Add(point - Vector3.right * margin);
        }
    }
}
