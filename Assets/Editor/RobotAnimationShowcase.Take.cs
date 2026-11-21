using System;
using System.Linq;
using FrankRetarget;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZeroSpace.Showcase;
using Object = UnityEngine.Object;

public static partial class RobotAnimationShowcase
{
    internal sealed class Take : IDisposable
    {
        public readonly CombatTripletData Move;
        public readonly FrankTestActor Actor;
        public readonly Studio Studio;
        public readonly float Duration;
        public readonly BattleSfxBank.Move Profile;
        public readonly BattleSfxBank Bank;
        public readonly Effects Vfx;
        private readonly FrankTestDriver template;
        private readonly Mesh baked = new Mesh();
        private Bounds fitted;
        private float floorOffset;
        private readonly Vector3 home;
        public string FrameBounds => fitted.ToString();
        public float FloorOffset => floorOffset;

        public Take(Studio studio, CombatTripletData move, BattleSfxBank bank, BattleVfxPlayer vfx)
        {
            Studio = studio;
            Move = move;
            Bank = bank;
            Profile = bank ? bank.FindMove(move) : null;
            var pair = move.sourcePair;
            Duration = pair.attacks ? pair.attacks.Duration : pair.attack.length;
            home = studio.Character.transform.position;
            template = Object.Instantiate(pair.attackerDriver);
            SceneManager.MoveGameObjectToScene(template.gameObject, studio.Scene);
            template.name = "Isolated default humanoid calibration";
            template.gameObject.SetActive(false);
            PepeShowcaseRetarget.Adapt(template, studio.Character);
            var root = new GameObject("Air attack playback (no opponent)");
            SceneManager.MoveGameObjectToScene(root, studio.Scene);
            Actor = root.AddComponent<FrankTestActor>();
            Actor.character = studio.Character;
            Actor.characterName = "Default Robot";
            bool weapons = pair.showWeapon || move.weapon != TrumpWeaponManager.WeaponType.None;
            Actor.ConfigureSource(template, pair.attack, true, weapons && !pair.attackerWeaponPrefab,
                pair.unarmedIndex >= 0, true);
            Actor.activeDriver.gameObject.SetActive(true);
            if (pair.attacks) Actor.SetAttackTrack(pair.attacks);
            if (pair.attackerWeaponPrefab)
            {
                Actor.AttachSourceWeapon(pair.attackerWeaponPrefab, pair.attackerWeaponSocket);
            }
            studio.RegisterSkins(Actor.Pose.weaponRenderers.OfType<SkinnedMeshRenderer>());
            Fit();
            Vfx = new Effects(this, vfx);
        }

        public void Sample(float time)
        {
            Studio.Character.transform.position = home;
            Actor.Evaluate(Mathf.Clamp(time, 0, Duration));
        }

        private void Fit()
        {
            bool first = true;
            float minimumY = float.PositiveInfinity;
            int samples = Mathf.CeilToInt(Duration * 20);
            for (int i = 0; i <= samples; i++)
            {
                Sample(Mathf.Min(i / 20f, Duration));
                var bounds = BodyBounds();
                minimumY = Mathf.Min(minimumY, bounds.min.y);
                var hip = Actor.Pose.targetHips.position;
                bounds.center -= hip;
                if (first) fitted = bounds;
                else fitted.Encapsulate(bounds);
                first = false;
            }
            floorOffset = -minimumY + .012f;
            fitted.Expand(new Vector3(.5f, .45f, .8f));
            // Authored spear throws leave the performer by several metres. Keep this
            // a full-body demonstration instead of zooming out to follow the projectile.
            if (Move.weapon != TrumpWeaponManager.WeaponType.None)
            {
                fitted.center += Vector3.forward * .55f;
                fitted.Expand(new Vector3(0, .2f, 1.2f));
            }
            Studio.Frame(fitted);
            // Move the complete source rig once, so manual VFX pre-sampling uses
            // exactly the same origin as visible poses and authored prop tracks.
            Actor.transform.position = home + Vector3.up * floorOffset;
            Sample(0);
        }

        private Bounds BodyBounds()
        {
            var bounds = new Bounds(Actor.Pose.targetHips.position, Vector3.zero);
            foreach (var skin in Studio.Character.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                skin.BakeMesh(baked);
                var local = baked.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var delta = Vector3.Scale(local.extents,
                        new Vector3((corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1,
                            (corner & 4) == 0 ? -1 : 1));
                    bounds.Encapsulate(skin.transform.TransformPoint(local.center + delta));
                }
            }
            return bounds;
        }

        public void CameraFollow()
        {
            var center = fitted.center;
            var hip = Actor.Pose.targetHips.position;
            center += hip;
            Studio.Camera.transform.position = center + Vector3.right * 9;
        }

        public void Dispose()
        {
            Vfx?.Dispose();
            if (Actor)
            {
                Actor.Clear();
                Object.DestroyImmediate(Actor.gameObject);
            }
            Object.DestroyImmediate(template.gameObject);
            Object.DestroyImmediate(baked);
        }
    }
}
