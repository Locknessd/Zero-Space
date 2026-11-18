using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>Owned runtime URP copy: higher image quality without changing animation/physics clocks.</summary>
public sealed class BomRendererQuality : MonoBehaviour
{
    public const float HighRenderScale = 1.15f;
    private UniversalRenderPipelineAsset owned;
    private RenderPipelineAsset previous;
    private AnisotropicFiltering oldAnisotropic;
    private int oldMipmapLimit;
    private readonly FrameTiming[] timings = new FrameTiming[1];
    private double nextSample;
    private double nextLog;
    private int overBudget;
    private int underBudget;
    private bool adaptive;
    public double GpuFrameMilliseconds { get; private set; }
    public double CpuFrameMilliseconds { get; private set; }
    public float EffectiveRenderScale => owned ? owned.renderScale : 1;
    public static bool HighRequested => !string.Equals(Environment.GetEnvironmentVariable("BOM_RENDERER_QUALITY"),
        "balanced", StringComparison.OrdinalIgnoreCase);

    public void Initialize()
    {
        if (owned) return;
        previous = QualitySettings.renderPipeline;
        var source = Resources.Load<UniversalRenderPipelineAsset>("Bom/AnimeCartoonPipeline") ??
            previous as UniversalRenderPipelineAsset ??
            GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (!source)
        {
            Debug.LogWarning("[BOM Quality] Active pipeline is not URP; high profile was not applied.");
            return;
        }
        owned = Instantiate(source);
        owned.name = "BOM high quality (owned runtime copy)";
        owned.renderScale = HighRequested ? HighRenderScale : 1;
        owned.msaaSampleCount = 4;
        owned.mainLightShadowmapResolution = HighRequested ? 4096 : 2048;
        owned.shadowCascadeCount = HighRequested ? 4 : 2;
        owned.cascade4Split = new Vector3(.1f, .28f, .55f);
        oldAnisotropic = QualitySettings.anisotropicFiltering;
        oldMipmapLimit = QualitySettings.globalTextureMipmapLimit;
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        QualitySettings.globalTextureMipmapLimit = 0;
        QualitySettings.renderPipeline = owned;
        adaptive = HighRequested && Environment.GetEnvironmentVariable("BOM_ADAPTIVE_RENDER_SCALE") != "0";
        nextLog = Time.realtimeSinceStartupAsDouble + 5;
        Debug.Log("[BOM Quality] profile=" + (HighRequested ? "high" : "balanced") +
            " URP scale=" + owned.renderScale + " MSAA=" + owned.msaaSampleCount +
            " shadows=" + owned.mainLightShadowmapResolution + " cascades=" + owned.shadowCascadeCount +
            "; output resolution comes from the streaming profile. Measure actual GPU utilization on the host.");
    }

    private void Update()
    {
        if (!owned) return;
        FrameTimingManager.CaptureFrameTimings();
        double now = Time.realtimeSinceStartupAsDouble;
        if (now >= nextSample)
        {
            nextSample = now + 2;
            if (FrameTimingManager.GetLatestTimings(1, timings) > 0)
            {
                CpuFrameMilliseconds = timings[0].cpuFrameTime;
                GpuFrameMilliseconds = timings[0].gpuFrameTime;
                if (adaptive) AdjustScale(GpuFrameMilliseconds);
            }
        }
        if (now < nextLog) return;
        nextLog = now + 5;
        float ratio = Screen.width * (float)Screen.height * EffectiveRenderScale * EffectiveRenderScale /
            (1280f * 720f);
        Debug.Log("[BOM Quality] renderScale=" + EffectiveRenderScale.ToString("F2") +
            " window=" + Screen.width + "x" + Screen.height + " pixelWorkVs720=" + ratio.ToString("F2") +
            " gpuFrameMs=" + (GpuFrameMilliseconds > 0 ? GpuFrameMilliseconds.ToString("F2") : "n/a") +
            " cpuFrameMs=" + (CpuFrameMilliseconds > 0 ? CpuFrameMilliseconds.ToString("F2") : "n/a") +
            " adaptive=" + adaptive + " gpuName=" + SystemInfo.graphicsDeviceName);
    }

    private void AdjustScale(double gpuMilliseconds)
    {
        // Unknown GPU timings are not treated as spare capacity. Hysteresis avoids RT resizing every frame.
        if (gpuMilliseconds <= 0 || double.IsNaN(gpuMilliseconds)) return;
        overBudget = gpuMilliseconds > 14.5 ? overBudget + 1 : 0;
        underBudget = gpuMilliseconds < 10 ? underBudget + 1 : 0;
        if (overBudget >= 3)
        {
            owned.renderScale = Mathf.Max(1, owned.renderScale - .05f);
            overBudget = 0;
        }
        else if (underBudget >= 5)
        {
            owned.renderScale = Mathf.Min(HighRenderScale, owned.renderScale + .05f);
            underBudget = 0;
        }
    }

    public void Restore()
    {
        if (!owned) return;
        if (QualitySettings.renderPipeline == owned) QualitySettings.renderPipeline = previous;
        QualitySettings.anisotropicFiltering = oldAnisotropic;
        QualitySettings.globalTextureMipmapLimit = oldMipmapLimit;
        if (Application.isPlaying) Destroy(owned);
        else DestroyImmediate(owned);
        owned = null;
    }

    private void OnDestroy() => Restore();
}
