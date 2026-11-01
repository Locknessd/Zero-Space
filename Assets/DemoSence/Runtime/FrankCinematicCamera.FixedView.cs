using UnityEngine;

namespace FrankRetarget
{
    public sealed partial class FrankCinematicCamera
    {
        [Header("Fixed image stage view")]
        [Tooltip("Follow the battle by translation with a constant rotation and lens.")]
        public bool fixedBattleView;
        public Vector3 fixedViewEuler = new Vector3(6f, 180f, 0f);
        public Vector3 fixedFocusOffset = new Vector3(0f, 1.8f, 0f);
        [Min(1f)] public float fixedViewDistance = 6.8f;
        [Range(20f, 60f)] public float fixedFieldOfView = 42f;
        [Min(.01f)] public float fixedFollowSeconds = .16f;
        public StreetBattleStage streetStage;

        Vector3 fixedViewVelocity;
        float fixedGround;
        bool fixedViewInitialized;

        bool ApplyFixedBattleView(float deltaTime, bool immediate)
        {
            if (!battle || !battle.leftCombat || !battle.rightCombat)
                return false;
            if (!battleCamera)
                battleCamera = GetComponent<Camera>();
            if (!battleCamera)
                return false;
            battleCamera.aspect = Mathf.Max(.05f,
                (float)battleCamera.pixelWidth / Mathf.Max(1, battleCamera.pixelHeight));

            Transform left = battle.leftCombat.Animator
                ? battle.leftCombat.Animator.transform : battle.leftCombat.transform;
            Transform right = battle.rightCombat.Animator
                ? battle.rightCombat.Animator.transform : battle.rightCombat.transform;
            Vector3 midpoint = (left.position + right.position) * .5f;
            if (!fixedViewInitialized)
                fixedGround = midpoint.y;

            CollectFramingPoints(framingPoints);
            if (streetStage)
                streetStage.PrepareFraming(ref midpoint, framingPoints, framingPointOwners);
            Quaternion rotation = Quaternion.Euler(fixedViewEuler);
            Vector3 focus = new Vector3(midpoint.x, fixedGround, midpoint.z) + fixedFocusOffset;
            float distance = Mathf.Max(1f, fixedViewDistance);
            var frame = new FrankCameraLibrary.Frame
            {
                focus = focus,
                position = focus - rotation * Vector3.forward * distance,
                fov = fixedFieldOfView
            };
            float aspect = Mathf.Max(.05f, battleCamera.aspect);
            float margin = Mathf.Clamp(viewportMargin, .05f, .15f);
            float correction = Mathf.Max(0f, RequiredDolly(frame, rotation, aspect, margin));
            frame.position -= rotation * Vector3.forward * correction;

            Vector3 position;
            if (immediate || !fixedViewInitialized)
            {
                position = frame.position;
                fixedViewVelocity = Vector3.zero;
            }
            else
            {
                position = Vector3.SmoothDamp(transform.position, frame.position, ref fixedViewVelocity,
                    fixedFollowSeconds, Mathf.Infinity, Mathf.Max(0f, deltaTime));
            }

            // Fit the smoothed position too: a sudden launch must not leave a body off screen.
            frame.position = position;
            correction = Mathf.Max(0f, RequiredDolly(frame, rotation, aspect, .05f));
            position -= rotation * Vector3.forward * correction;
            if (streetStage)
                position = streetStage.ClampCamera(position);
            battleCamera.orthographic = false;
            battleCamera.fieldOfView = fixedFieldOfView;
            transform.SetPositionAndRotation(position, rotation);
            ActiveShot = null;
            SafetyDolly = Mathf.Max(0f, Vector3.Distance(position, focus) - distance);
            fixedViewInitialized = true;
            return true;
        }
    }
}
