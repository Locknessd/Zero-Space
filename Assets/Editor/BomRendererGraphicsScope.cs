using System;
using UnityEditor;
using UnityEngine.Rendering;

/// <summary>Explicit Linux GL build for X11/VirtualGL. Restore the developer's settings afterward.</summary>
internal sealed class BomRendererGraphicsScope : IDisposable
{
    private readonly BuildTarget target;
    private readonly bool automatic;
    private readonly GraphicsDeviceType[] apis;
    private readonly bool frameTimings;
    private readonly bool linux;

    public BomRendererGraphicsScope(BuildTarget buildTarget)
    {
        target = buildTarget;
        linux = target == BuildTarget.StandaloneLinux64;
        frameTimings = PlayerSettings.enableFrameTimingStats;
        if (!linux) return;
        automatic = PlayerSettings.GetUseDefaultGraphicsAPIs(target);
        apis = PlayerSettings.GetGraphicsAPIs(target);
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
        PlayerSettings.SetGraphicsAPIs(target, new[] { GraphicsDeviceType.OpenGLCore });
        PlayerSettings.enableFrameTimingStats = true;
    }

    public void Dispose()
    {
        if (!linux) return;
        PlayerSettings.SetGraphicsAPIs(target, apis);
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, automatic);
        PlayerSettings.enableFrameTimingStats = frameTimings;
    }
}
