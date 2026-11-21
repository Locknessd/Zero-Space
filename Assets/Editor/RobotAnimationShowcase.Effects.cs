using System;
using System.Collections.Generic;
using System.Linq;
using CartoonFX;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using ZeroSpace.Showcase;
using Object = UnityEngine.Object;

public static partial class RobotAnimationShowcase
{
    internal sealed class Effects : IDisposable
    {
        private sealed class Burst
        {
            public GameObject root;
            public ParticleSystem[] particles;
            public float start;
        }
        private readonly Take take;
        private readonly BattleVfxPlayer assets;
        private readonly PepeShowcaseLibrary library;
        private readonly PepeShowcaseLibrary.Take cueTake;
        private readonly PepeShowcasePresentation presentation;
        private readonly List<Burst> bursts = new List<Burst>();
        private readonly Dictionary<Material, Material> previewMaterials = new Dictionary<Material, Material>();
        private readonly float[] contacts;
        private readonly Transform[] contactBones;
        private Material muzzleMaterial;
        private int next;
        private float previous;
        public int BurstCount { get; private set; }
        public int TrailFrames { get; private set; }
        public int MuzzleCount { get; private set; }

        public Effects(Take owner, BattleVfxPlayer source)
        {
            take = owner;
            assets = source;
            contacts = BattleHitDamageSequence.ContactTimes(take.Profile, take.Duration);
            contactBones = ContactBones();
            var root = new GameObject("Showcase actual weapon trails and air VFX");
            SceneManager.MoveGameObjectToScene(root, take.Studio.Scene);
            presentation = root.AddComponent<PepeShowcasePresentation>();
            library = ScriptableObject.CreateInstance<PepeShowcaseLibrary>();
            library.weaponTrailMaterial = source.weaponTrails ? source.weaponTrails.material : null;
            library.bladeGeometry = source.weaponTrails ? source.weaponTrails.staticBlades :
                Array.Empty<BattleWeaponTrails.StaticBlade>();
            library.muzzlePrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/DemoSence/InsaneCombos/GunMuzzleFlash.prefab");
            cueTake = new PepeShowcaseLibrary.Take {
                animation = take.Move.sourcePair.attack, attackTrack = take.Move.sourcePair.attacks,
                sourceEndSeconds = take.Duration, slashPrefab = source.lightSwing, slashScale = 1.5f,
                trailColor = new Color(.4f, .85f, 1, .8f), trailLifetime = .11f,
                cues = contacts.Select(time => new PepeShowcaseLibrary.Cue {
                    seconds = time, swing = take.Move.weapon != TrumpWeaponManager.WeaponType.None,
                    effectStart = Mathf.Max(0, time - .22f), effectEnd = Mathf.Min(take.Duration, time + .12f)
                }).ToArray()
            };
            presentation.ResetTake(take.Actor, cueTake, library, take.Studio.Camera);
        }

        public void Step(float seconds)
        {
            while (next < contacts.Length && contacts[next] <= seconds)
            {
                var cue = cueTake.cues[next++];
                bool gun = take.Profile?.cues?.Any(c => Mathf.Abs(c.seconds - cue.seconds) < .02f &&
                    (c.group?.Contains("gun") == true || c.group?.Contains("shot") == true)) == true;
                cue.gun = gun;
                presentation.Trigger(cue, false, take.Actor);
                if (gun)
                {
                    MuzzleCount++;
                    PreparePreviewTextures(take.Actor.activeDriver.gameObject);
                }
                if (!gun) AirBurst(seconds);
            }
            presentation.Step(Mathf.Max(0, seconds - previous), take.Actor, seconds);
            if (presentation.ActiveSweepCount > 0) TrailFrames++;
            foreach (var burst in bursts)
            {
                float age = seconds - burst.start;
                if (age > .65f) { burst.root.SetActive(false); continue; }
                foreach (var particles in burst.particles) particles.Simulate(age, false, true, false);
            }
            previous = seconds;
        }

        private void AirBurst(float time)
        {
            bool unarmed = take.Move.weapon == TrumpWeaponManager.WeaponType.None;
            var prefab = unarmed
                ? AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Vfx/Battle/LightHit.prefab") : assets.lightSwing;
            if (!prefab) return;
            var root = Object.Instantiate(prefab);
            SceneManager.MoveGameObjectToScene(root, take.Studio.Scene);
            root.name = "Air accent (no receiver)";
            var hand = unarmed ? contactBones[Mathf.Clamp(next - 1, 0, contactBones.Length - 1)] :
                take.Studio.Character.GetBoneTransform(HumanBodyBones.RightHand);
            root.transform.position = hand.position + Vector3.forward * .22f;
            root.transform.rotation = take.Studio.Camera.transform.rotation;
            root.transform.localScale *= unarmed ? 2.5f : 1.3f;
            PreparePreviewTextures(root);
            foreach (var controller in root.GetComponentsInChildren<CFXR_Effect>(true))
            {
                controller.clearBehavior = CFXR_Effect.ClearBehavior.None;
                if (controller.cameraShake != null) controller.cameraShake.enabled = false;
                controller.enabled = false;
            }
            foreach (var audio in root.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
            var systems = root.GetComponentsInChildren<ParticleSystem>(true);
            foreach (var particles in systems)
            {
                var main = particles.main;
                main.stopAction = ParticleSystemStopAction.None;
                main.loop = false;
                particles.useAutoRandomSeed = false;
                particles.randomSeed = 42;
                particles.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            bursts.Add(new Burst { root = root, particles = systems, start = time });
            BurstCount++;
        }

        public void Dispose()
        {
            foreach (var burst in bursts) if (burst.root) Object.DestroyImmediate(burst.root);
            Object.DestroyImmediate(presentation.gameObject);
            Object.DestroyImmediate(library);
            foreach (var material in previewMaterials.Values) Object.DestroyImmediate(material);
            if (muzzleMaterial) Object.DestroyImmediate(muzzleMaterial);
        }

        private Transform[] ContactBones()
        {
            var candidates = new[] { HumanBodyBones.RightHand, HumanBodyBones.LeftHand,
                HumanBodyBones.RightFoot, HumanBodyBones.LeftFoot };
            var result = new Transform[contacts.Length];
            for (int i = 0; i < contacts.Length; i++)
            {
                var bones = candidates.Select(take.Studio.Character.GetBoneTransform).ToArray();
                take.Sample(Mathf.Max(0, contacts[i] - 1f / Rate));
                var positions = bones.Select(bone => bone.position).ToArray();
                take.Sample(Mathf.Min(take.Duration, contacts[i] + 1f / Rate));
                int fastest = 0;
                for (int b = 1; b < bones.Length; b++)
                    if ((bones[b].position - positions[b]).sqrMagnitude >
                        (bones[fastest].position - positions[fastest]).sqrMagnitude) fastest = b;
                result[i] = bones[fastest];
            }
            take.Sample(0);
            return result;
        }

        // Some converted effects retain their texture under the original shader's property name.
        // Resolve it on transient capture materials only; never edit a game's shared material.
        private void PreparePreviewTextures(GameObject root)
        {
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name.StartsWith("GunMuzzleFlash", StringComparison.Ordinal))
                {
                    if (!muzzleMaterial)
                    {
                        muzzleMaterial = new Material(Shader.Find("Battle/URP/Particle"));
                        muzzleMaterial.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>(
                            "Assets/JMO Assets/Cartoon FX Remaster/CFXR Assets/Graphics/cfxr flare.png"));
                        muzzleMaterial.SetColor("_TintColor", new Color(1, .9f, .65f, 1));
                        muzzleMaterial.SetFloat("_DstBlend", 1);
                        muzzleMaterial.SetFloat("_Intensity", 2);
                    }
                    renderer.sharedMaterial = muzzleMaterial;
                }
                var slots = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    var material = slots[i];
                    if (!material || material.shader.name != "Battle/URP/Particle" || material.GetTexture("_MainTex"))
                        continue;
                    if (!previewMaterials.TryGetValue(material, out var copy))
                    {
                        var serialized = new SerializedObject(material);
                        var textures = serialized.FindProperty("m_SavedProperties.m_TexEnvs");
                        for (int entry = 0; entry < textures.arraySize; entry++)
                        {
                            var item = textures.GetArrayElementAtIndex(entry);
                            if (item.FindPropertyRelative("first").stringValue != "_MainTexture") continue;
                            var data = item.FindPropertyRelative("second");
                            var texture = data.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
                            if (!texture) break;
                            copy = new Material(material);
                            copy.name = material.name + " (isolated showcase)";
                            copy.SetTexture("_MainTex", texture);
                            copy.SetTextureScale("_MainTex", data.FindPropertyRelative("m_Scale").vector2Value);
                            copy.SetTextureOffset("_MainTex", data.FindPropertyRelative("m_Offset").vector2Value);
                            break;
                        }
                        previewMaterials.Add(material, copy);
                    }
                    if (!copy) continue;
                    slots[i] = copy;
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = slots;
            }
        }
    }
}
