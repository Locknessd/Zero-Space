using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FrankRetarget.Editor
{
    public static partial class CombatExpansionEragonSetup
    {
        internal const string WhiteBloodPath = RepeatFolder + "/WhiteBlood.prefab";

        static void PrepareWhiteBlood()
        {
            var root = new GameObject("Eragon White Blood");
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            try
            {
                var particles = root.AddComponent<ParticleSystem>();
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = particles.main;
                main.duration = .1f;
                main.loop = false;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.useUnscaledTime = true;
                main.maxParticles = 48;
                main.startLifetime = new ParticleSystem.MinMaxCurve(.22f, .48f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.4f);
                main.startSize3D = true;
                main.startSizeX = new ParticleSystem.MinMaxCurve(.025f, .05f);
                main.startSizeY = new ParticleSystem.MinMaxCurve(.025f, .05f);
                main.startSizeZ = new ParticleSystem.MinMaxCurve(.05f, .1f);
                main.startColor = Color.white;
                main.gravityModifier = .8f;
                var emission = particles.emission;
                emission.rateOverTime = 0;
                emission.SetBursts(new[] { new ParticleSystem.Burst(0, 26) });
                var shape = particles.shape;
                shape.enabled = true;
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 32;
                shape.radius = .018f;
                shape.length = 0;
                shape.alignToDirection = true;
                var size = particles.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, new AnimationCurve(
                    new Keyframe(0, .65f), new Keyframe(.12f, 1),
                    new Keyframe(.65f, .85f), new Keyframe(1, 0)));
                var renderer = particles.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Mesh;
                renderer.mesh = sphere.GetComponent<MeshFilter>().sharedMesh;
                renderer.sharedMaterial = WhiteBloodMaterial();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                PrefabUtility.SaveAsPrefabAsset(root, WhiteBloodPath);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sphere);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }

        static Material WhiteBloodMaterial()
        {
            string path = RepeatFolder + "/WhiteBlood.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material)
                return material;
            var shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (!shader)
                throw new InvalidOperationException("Missing URP particle shader for Eragon white blood.");
            material = new Material(shader) { name = "Eragon White Blood" };
            material.SetColor("_BaseColor", Color.white);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void RequireWhiteBlood(FrankBattlePairPlayback playback, BattleSfxBank bank)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WhiteBloodPath);
            var cues = bank.FindMove(playback.Move).cues.Where(cue => cue.group == "heavy_hit").ToArray();
            if (!prefab || cues.Length != RepeatCount ||
                cues.Any(cue => cue.impactPrefab != prefab || !cue.impactAtWeaponTip))
                throw new InvalidOperationException("Eragon requires five white-blood weapon-tip cues.");
            foreach (var cue in cues)
            {
                playback.EvaluateAt(cue.seconds);
                var actor = playback.AttackerActor;
                var capsule = actor.Pose.weaponRenderers.Single(renderer =>
                    renderer && renderer.enabled && renderer.gameObject.activeInHierarchy);
                if (!actor.TryGetSourceWeaponTip(out Vector3 point, out Vector3 direction) ||
                    Vector3.Distance(point, capsule.transform.TransformPoint(Vector3.up)) > .0001f ||
                    Vector3.Dot(direction, capsule.transform.up) < .999f)
                    throw new InvalidOperationException("White-blood emitter is not at the capsule's forward tip.");
            }
        }

        static void RequireWhiteBloodScope(CharacterCombat[] fighters, BattleSfxBank bank)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WhiteBloodPath);
            foreach (var fighter in fighters)
            foreach (var move in fighter.lightCombatMoves.Concat(fighter.heavyCombatMoves))
            {
                if (move == null || move.moveName == ActionId)
                    continue;
                var profile = bank.FindMove(move);
                if (profile?.cues != null && profile.cues.Any(cue => cue.impactPrefab == prefab))
                    throw new InvalidOperationException("White blood leaked into another action: " + move.moveName);
            }
        }
    }
}
