using System;
using UnityEngine;
using UnityEngine.Rendering;

public sealed class BattleVenue : MonoBehaviour
{
    [Serializable]
    public struct Lighting
    {
        public Material sky;
        public Color haze, zenith, horizon, ground, sun, fill, rim;
        public float fogDensity, sunStrength, fillStrength, rimStrength;
        public Quaternion sunRotation;
    }

    [Serializable]
    public struct BakedSurface
    {
        public Renderer renderer;
        public int atlas;
        public Vector4 scaleOffset;
    }

    public Lighting lighting;
    public LightProbes probes;
    public Cubemap reflection;
    public Texture2D[] lightmaps = Array.Empty<Texture2D>();
    public Texture2D[] directions = Array.Empty<Texture2D>();
    public BakedSurface[] surfaces = Array.Empty<BakedSurface>();

    public void ApplyBakedLighting(LightmapData[] sceneMaps)
    {
        var maps = new LightmapData[sceneMaps.Length + lightmaps.Length];
        Array.Copy(sceneMaps, maps, sceneMaps.Length);
        for (int i = 0; i < lightmaps.Length; i++)
            maps[sceneMaps.Length + i] = new LightmapData { lightmapColor = lightmaps[i], lightmapDir = directions[i] };
        LightmapSettings.lightmaps = maps;
        foreach (var surface in surfaces)
        {
            surface.renderer.lightmapIndex = sceneMaps.Length + surface.atlas;
            surface.renderer.lightmapScaleOffset = surface.scaleOffset;
        }
        LightmapSettings.lightProbes = probes;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = reflection;
    }
}
