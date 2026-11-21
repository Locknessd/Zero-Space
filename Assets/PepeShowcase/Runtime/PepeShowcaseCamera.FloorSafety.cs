using UnityEngine;

namespace ZeroSpace.Showcase
{
    public sealed partial class PepeShowcaseCamera
    {
        [Header("Stage floor clearance")]
        public bool keepAboveStageFloor;
        [Range(0, 25)] public float raisedShotPitch = 9;
        [Range(1, 25)] public float minimumShotPitch = 7;
        [Min(.1f)] public float minimumCameraClearance = .85f;
        public float stageFloorY;
        public float MinimumCameraY => stageFloorY + minimumCameraClearance;

        float StageSafePitch(float pitch) => keepAboveStageFloor ?
            Mathf.Max(minimumShotPitch, pitch + raisedShotPitch) : pitch;

        void KeepCameraAboveFloor(Vector3 focus)
        {
            if (!keepAboveStageFloor || output.transform.position.y >= MinimumCameraY) return;
            var position = output.transform.position;
            position.y = MinimumCameraY;
            output.transform.SetPositionAndRotation(position, Quaternion.LookRotation(focus - position, Vector3.up));
        }
    }
}
