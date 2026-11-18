using System;
using CartoonFX;
using UnityEngine;

/// <summary>Owns one pooled Cartoon FX instance. Shared source assets/materials are never modified.</summary>
public sealed partial class BomCartoonEffect : IDisposable
{
    public GameObject Root { get; }
    public BomStatusVfxCatalog.Entry Entry { get; }
    public bool Active => Root && Root.activeSelf;
    private readonly ParticleSystem[] particles;
    private readonly CFXR_Effect[] controllers;
    private readonly ParticleSystem primary;
    private readonly bool healing;
    private Transform cross;
    private Mesh crossMesh;
    private Material crossMaterial;
    private float stoppedAt;
    private float startedAt;

    public BomCartoonEffect(Transform pool, BomStatusVfxCatalog.Entry entry, bool isHealing)
    {
        Entry = entry;
        healing = isHealing;
        // Instantiate inactive: configure auto-destruction, camera shake and lights before OnEnable.
        var staging = new GameObject("Inactive Cartoon FX staging");
        staging.transform.SetParent(pool, false);
        staging.SetActive(false);
        Root = UnityEngine.Object.Instantiate(entry.prefab, staging.transform, false);
        Root.name = "BOM Cartoon " + entry.kind;
        Root.SetActive(false);
        particles = Root.GetComponentsInChildren<ParticleSystem>(true);
        controllers = Root.GetComponentsInChildren<CFXR_Effect>(true);
        primary = Root.GetComponent<ParticleSystem>();
        foreach (var renderer in Root.GetComponentsInChildren<ParticleSystemRenderer>(true))
        {
            renderer.maxParticleSize = Mathf.Min(.12f, renderer.maxParticleSize);
            if ((entry.kind == "POISON" || entry.kind == "ANTI_HEAL") &&
                renderer.renderMode == ParticleSystemRenderMode.Stretch)
                renderer.renderMode = ParticleSystemRenderMode.Billboard;
        }
        foreach (var controller in controllers)
        {
            controller.clearBehavior = CFXR_Effect.ClearBehavior.None;
            if (controller.cameraShake != null) controller.cameraShake.enabled = false;
            controller.animatedLights = Array.Empty<CFXR_Effect.AnimatedLight>();
        }
        foreach (var light in Root.GetComponentsInChildren<Light>(true)) light.enabled = false;
        foreach (var audio in Root.GetComponentsInChildren<AudioSource>(true)) audio.enabled = false;
        foreach (var particle in particles)
        {
            var main = particle.main;
            main.stopAction = ParticleSystemStopAction.None;
            main.playOnAwake = false;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            main.maxParticles = Mathf.Min(64, main.maxParticles);
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.startColor = BomParticleTint.Recolor(main.startColor, entry.tint);
            // Preserve the authored fade curve while making the chosen status colour unambiguous.
            var lifetime = particle.colorOverLifetime;
            if (lifetime.enabled)
            {
                lifetime.color = BomParticleTint.Recolor(lifetime.color, Color.white);
            }
            particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        Root.transform.localScale *= entry.scale;
        if (healing) CreateCross();
        Root.transform.SetParent(pool, false);
        Remove(staging);
    }

    public void Restart(float duration = float.PositiveInfinity)
    {
        Stop();
        if (!Root) return;
        foreach (var controller in controllers) if (controller) controller.ResetState();
        startedAt = Time.unscaledTime;
        stoppedAt = Time.unscaledTime + duration;
        Root.SetActive(true);
        if (primary) primary.Play(true);
    }

    public void Tick(Vector3 feet, float height, int slot, Camera camera)
    {
        if (!Active) return;
        if (Time.unscaledTime >= stoppedAt) { Stop(); return; }
        var spread = healing ? Vector3.zero : Vector3.right * ((slot - 1) * .12f);
        Root.transform.position = feet + Vector3.up * (Entry.height * height + .06f) + spread;
        if (primary && !primary.IsAlive(true)) primary.Play(true);
        if (cross)
        {
            float age = Mathf.Repeat(Time.unscaledTime - startedAt, .9f);
            cross.position = feet + Vector3.up * (height * (.35f + .25f * age));
            if (camera)
            {
                cross.position += camera.transform.right * .35f - camera.transform.forward * 1.1f;
                cross.rotation = camera.transform.rotation;
            }
            if (crossMaterial)
                crossMaterial.SetColor("_Tint", new Color(.2f, 1, .45f,
                    Mathf.Clamp01((stoppedAt - Time.unscaledTime) * 3)));
        }
    }

    public void Stop()
    {
        if (!Root) return;
        foreach (var particle in particles)
            if (particle) particle.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        Root.SetActive(false);
    }

    public void Dispose()
    {
        Remove(Root);
        Remove(crossMaterial);
        Remove(crossMesh);
    }

    private static void Remove(UnityEngine.Object value)
    {
        if (!value) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(value);
        else UnityEngine.Object.DestroyImmediate(value);
    }
}
