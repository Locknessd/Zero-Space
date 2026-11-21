using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseCapture
    {
        internal static void InspectPhantomAngles()
        {
            var report = new StringBuilder("yaw,pitch,distance,finalScreenBodyHeight\n");
            using (var session = new PepeShowcaseSession(FrankRetargetBuilder.PhantomScene))
            {
                var showcase = session.showcase;
                int final = showcase.library.takes.Length - 1;
                var take = showcase.library.takes[final];
                var poses = new List<Vector3[]>();
                var bones = new[] { HumanBodyBones.Head, HumanBodyBones.Hips, HumanBodyBones.LeftShoulder,
                    HumanBodyBones.RightShoulder, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
                    HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot };
                int samples = Mathf.CeilToInt(take.Duration * 60);
                for (int sample = 0; sample <= samples; sample++)
                {
                    showcase.Evaluate(showcase.library.TakeStart(final) +
                        Mathf.Min(sample / 60f, take.Duration - .0001f), 0, false);
                    var points = bones.Select(bone => showcase.character.GetBoneTransform(bone).position).ToList();
                    points.Add(points[0] + Vector3.up * .32f);
                    poses.Add(points.ToArray());
                }
                var last = poses[poses.Count - 1];
                float tangent = Mathf.Tan(showcase.director.fieldOfView * Mathf.Deg2Rad * .5f);
                float vertical = tangent * .9f;
                float horizontal = tangent * showcase.director.output.aspect * .95f;
                foreach (float yaw in new[] { -35f, -28f, -12f, 0f, 20f, 35f })
                    foreach (float pitch in new[] { 6f, 18f, 30f, 42f })
                    {
                        var rotation = Quaternion.Euler(pitch, 180 + yaw, 0);
                        var inverse = Quaternion.Inverse(rotation);
                        var corners = new List<Vector3>();
                        var trajectory = new Bounds();
                        bool first = true;
                        foreach (var pose in poses)
                        {
                            var bounds = new Bounds(inverse * pose[1], Vector3.one * .05f);
                            foreach (var point in pose) bounds.Encapsulate(inverse * point);
                            bounds.Expand(.2f);
                            if (first) trajectory = bounds;
                            else trajectory.Encapsulate(bounds);
                            first = false;
                            for (int corner = 0; corner < 8; corner++)
                                corners.Add(bounds.center + Vector3.Scale(bounds.extents, new Vector3(
                                    (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1,
                                    (corner & 4) == 0 ? -1 : 1)));
                        }
                        var focus = trajectory.center;
                        focus.x = (corners.Max(p => p.x - horizontal * p.z) +
                            corners.Min(p => p.x + horizontal * p.z)) * .5f;
                        focus.y = (corners.Max(p => p.y - vertical * p.z) +
                            corners.Min(p => p.y + vertical * p.z)) * .5f;
                        float distance = take.cameraDistance;
                        foreach (var point in corners)
                        {
                            var local = point - focus;
                            distance = Mathf.Max(distance, Mathf.Abs(local.x) / horizontal - local.z,
                                Mathf.Abs(local.y) / vertical - local.z);
                        }
                        distance = Mathf.Max(9.3f, distance * 1.025f);
                        var camera = focus - Vector3.forward * distance;
                        var head = inverse * last[8] - camera;
                        var feet = inverse * Vector3.Lerp(last[6], last[7], .5f) - camera;
                        float height = Mathf.Abs(head.y / head.z - feet.y / feet.z) / (2 * tangent);
                        report.AppendLine(yaw + "," + pitch + "," + distance + "," + height);
                    }
            }
            File.WriteAllText(PhantomRosterTrailerBatch.Output + "/FinalAngles.csv", report.ToString());
        }
    }

    public static partial class FrankRetargetBuilder
    {
        [Serializable]
        sealed class PhantomAngleChoice
        {
            public float yaw;
            public float pitch;
        }

        public static void InspectPhantomFinalAngles() => PepeShowcaseCapture.InspectPhantomAngles();

        public static void ApplyPhantomFinalAngle()
        {
            var choice = JsonUtility.FromJson<PhantomAngleChoice>(File.ReadAllText(
                PhantomRosterTrailerBatch.Output + "/FinalCameraChoice.json"));
            var previous = SceneManager.GetActiveScene();
            var scene = EditorSceneManager.OpenScene(PhantomScene, OpenSceneMode.Additive);
            try
            {
                var showcase = scene.GetRootGameObjects()
                    .Select(root => root.GetComponent<ZeroSpace.Showcase.PepeAttackShowcase>()).Single(item => item);
                showcase.director.phantomLockedYaw = choice.yaw;
                showcase.director.phantomLockedPitch = choice.pitch;
                if (!EditorSceneManager.SaveScene(scene)) throw new IOException("Could not save final camera angle.");
            }
            finally
            {
                EditorSceneManager.CloseScene(scene, true);
                if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }
    }
}
