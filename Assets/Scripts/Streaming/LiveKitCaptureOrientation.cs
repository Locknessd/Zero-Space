using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Resolve the GPU copy transform before the existing SDK-compatible readback flip.</summary>
public static class LiveKitCaptureOrientation
{
    public static bool ResolveFlip(bool baselineFlip) => ResolveFlip(baselineFlip, Application.platform,
        SystemInfo.graphicsDeviceType, SystemInfo.graphicsUVStartsAtTop);

    public static bool ResolveFlip(bool baselineFlip, RuntimePlatform platform,
        GraphicsDeviceType graphics, bool uvStartsAtTop)
    {
        bool windows = platform == RuntimePlatform.WindowsPlayer || platform == RuntimePlatform.WindowsEditor;
        bool direct3D = graphics == GraphicsDeviceType.Direct3D11 || graphics == GraphicsDeviceType.Direct3D12;
        // The historical draw compensation is correct on the deployed Linux OpenGL path.
        // D3D top-origin targets require its inverse to produce WebRTC's top-down RGBA rows.
        return baselineFlip ^ (windows && direct3D && uvStartsAtTop);
    }
}
