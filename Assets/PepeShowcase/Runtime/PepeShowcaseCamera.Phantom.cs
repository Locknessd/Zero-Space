using UnityEngine;

namespace ZeroSpace.Showcase
{
    public sealed partial class PepeShowcaseCamera
    {
        [Header("Phantom Blade showcase camera")]
        public bool phantomBladeReference;
        [Range(6, 12)] public float phantomLockedDistance = 9.3f;
        [Range(-60, 60)] public float phantomLockedYaw = 35;
        [Range(0, 45)] public float phantomLockedPitch = 6;

        // Progress, yaw, pitch, roll. Adjacent takes share the same entry/exit angle.
        // Low hero angles open into a higher view for the broad airborne sweeps.
        static readonly Vector4[][] PhantomShots =
        {
            new[]
            {
                new Vector4(0, -38, -4, 0),
                new Vector4(.17f, -38, -5, -1.2f),
                new Vector4(.32f, -20, 2, -.4f),
                new Vector4(.5f, 14, 6, 1.2f),
                new Vector4(.7f, 40, 10, 1.4f),
                new Vector4(.85f, 22, 1, -.6f),
                new Vector4(1, 18, -3, 0)
            },
            new[]
            {
                new Vector4(0, 18, -3, 0),
                new Vector4(.25f, 30, -4, 1),
                new Vector4(.48f, 16, 2, .8f),
                new Vector4(.72f, -30, 6, -1.2f),
                new Vector4(1, -42, 0, 0)
            },
            new[]
            {
                new Vector4(0, -42, 0, 0),
                new Vector4(.22f, -25, -4, -1.4f),
                new Vector4(.5f, 20, 10, 1.4f),
                new Vector4(.75f, 42, 18, 1),
                new Vector4(1, 32, 2, 0)
            },
            new[]
            {
                new Vector4(0, 32, 2, 0),
                new Vector4(.23f, 12, -4, -1),
                new Vector4(.46f, -28, 8, -1.4f),
                new Vector4(.68f, -34, 16, -.5f),
                new Vector4(1, -12, 6, 0)
            }
        };

        Quaternion PhantomRotation(PepeAttackShowcase showcase, float seconds, float lift)
        {
            float progress = Mathf.Clamp01(seconds / showcase.library.takes[showcase.TakeIndex].Duration);
            var keys = PhantomShots[Mathf.Min(showcase.TakeIndex, PhantomShots.Length - 1)];
            int segment = 0;
            while (segment < keys.Length - 2 && progress > keys[segment + 1].x) segment++;
            var a = keys[segment];
            var b = keys[segment + 1];
            float weight = SmoothReference(Mathf.InverseLerp(a.x, b.x, progress));
            var value = Vector4.Lerp(a, b, weight);
            float pitch = value.z + Mathf.Sin(progress * Mathf.PI) * Mathf.Clamp(lift * 4, 0, 7);
            var rotation = Quaternion.Euler(StageSafePitch(pitch), 180 + value.y, value.w);
            int next = showcase.TakeIndex + 1;
            if (next < showcase.library.takes.Length && showcase.library.takes[next].lockCamera)
            {
                float duration = showcase.library.takes[showcase.TakeIndex].Duration;
                float lead = SmoothReference((seconds - duration + 1.05f) / 1.05f);
                rotation = Quaternion.Slerp(rotation, PhantomLockedRotation(), lead);
            }
            return rotation;
        }

        Quaternion PhantomLockedRotation() =>
            Quaternion.Euler(StageSafePitch(phantomLockedPitch), 180 + phantomLockedYaw, 0);

        Bounds PhantomViewBounds(PepeAttackShowcase showcase, Quaternion rotation)
        {
            var inverse = Quaternion.Inverse(rotation);
            var character = showcase.character;
            var bounds = new Bounds(inverse * character.GetBoneTransform(HumanBodyBones.Hips).position,
                Vector3.one * .05f);
            foreach (var human in FramingBones)
            {
                var bone = character.GetBoneTransform(human);
                if (bone) bounds.Encapsulate(inverse * bone.position);
            }
            var head = character.GetBoneTransform(HumanBodyBones.Head);
            bounds.Encapsulate(inverse * (head.position + Vector3.up * .32f));
            bounds.Expand(.2f);
            showcase.EncapsulateRosterHead(ref bounds, rotation);
            // Like the reference's close shots, a blade tip can leave the frame.
            // Fit the body and both hands without letting a long weapon force a distant camera.
            return bounds;
        }

        float PhantomDolly(PepeAttackShowcase showcase, float progress)
        {
            float seconds = progress * showcase.library.takes[showcase.TakeIndex].Duration;
            float release = 0;
            foreach (var cue in showcase.library.takes[showcase.TakeIndex].cues)
                if (cue.swing)
                    release = Mathf.Max(release, Mathf.Exp(-Mathf.Pow((seconds - cue.seconds - .08f) / .24f, 2)));
            return referenceDistance - .25f * Mathf.Sin(progress * Mathf.PI) + .65f * release;
        }

        Vector3 PlanPhantomLockedFocus(Bounds[] frames, Quaternion rotation)
        {
            float vertical = Mathf.Tan(fieldOfView * Mathf.Deg2Rad * .5f) * (1 - 2 * (margin + .025f));
            float horizontal = Mathf.Tan(fieldOfView * Mathf.Deg2Rad * .5f) * output.aspect * (1 - 2 * margin);
            float lowerX = float.MinValue;
            float upperX = float.MaxValue;
            float lowerY = float.MinValue;
            float upperY = float.MaxValue;
            var trajectory = frames[0];
            foreach (var frame in frames)
            {
                trajectory.Encapsulate(frame);
                for (int corner = 0; corner < 8; corner++)
                {
                    var point = frame.center + Vector3.Scale(frame.extents, new Vector3(
                        (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1,
                        (corner & 4) == 0 ? -1 : 1));
                    lowerX = Mathf.Max(lowerX, point.x - horizontal * point.z);
                    upperX = Mathf.Min(upperX, point.x + horizontal * point.z);
                    lowerY = Mathf.Max(lowerY, point.y - vertical * point.z);
                    upperY = Mathf.Min(upperY, point.y + vertical * point.z);
                }
            }
            // Balance the perspective limits of the entire blink path, including its depth.
            // A long blade or a distant pose must not bias the camera's fixed center.
            var focus = trajectory.center;
            focus.x = (lowerX + upperX) * .5f;
            focus.y = (lowerY + upperY) * .5f;
            return rotation * focus;
        }
    }
}
