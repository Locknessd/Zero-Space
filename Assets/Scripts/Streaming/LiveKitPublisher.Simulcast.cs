using System;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    [Header("Three quality levels (requires BOM native FFI extension)")]
    [SerializeField] private bool enableSimulcast = true;
    [SerializeField] private int lowSimulcastHeight = 480;
    [SerializeField] private int lowSimulcastBitrateKbps = 1000;
    [SerializeField] private int mediumSimulcastBitrateKbps = 2500;
    private bool simulcastNativeReady;

    // This is our implemented extension, not an assumed upstream Unity SDK API.
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_simulcast_v2(uint fps, uint lowWidth, uint lowHeight,
        uint lowKbps, uint mediumKbps);
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_simulcast_480_contract_v1();
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_software_simulcast_v1();

    private void ApplySimulcastProfile()
    {
        if (readEnvironmentVariables)
        {
            string enabled = Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_SIMULCAST");
            if (enabled != null) enableSimulcast = enabled == "1" || enabled.Equals("auto", StringComparison.OrdinalIgnoreCase);
            string requestedLow = Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_LOW_HEIGHT");
            if (requestedLow != null && requestedLow != "480")
                throw new InvalidOperationException("LIVEKIT_VIDEO_LOW_HEIGHT must be 480 for this production release.");
            lowSimulcastHeight = requestedLow == null ? lowSimulcastHeight : 480;
            lowSimulcastBitrateKbps = ReadInteger("LIVEKIT_VIDEO_LOW_BITRATE_KBPS", lowSimulcastBitrateKbps, 100, 10000);
            mediumSimulcastBitrateKbps = ReadInteger("LIVEKIT_VIDEO_MEDIUM_BITRATE_KBPS",
                mediumSimulcastBitrateKbps, 100, 10000);
        }
        simulcastNativeReady = false;
        if (!enableSimulcast)
        {
            if (!Application.isEditor && BomRendererSettings.Enabled)
                throw new InvalidOperationException("Production requires three NVENC layers; single-layer fallback is refused.");
            return; // Offline Editor policy tests can bypass the unavailable Linux native library.
        }
        if (lowSimulcastHeight != 480)
            throw new InvalidOperationException("Production requires an 854x480 lower layer on simulcast ABI v2.");
        if (lowSimulcastBitrateKbps >= mediumSimulcastBitrateKbps || mediumSimulcastBitrateKbps >= bitrateKbps)
            throw new InvalidOperationException("Require low bitrate < medium bitrate < high bitrate.");
        string variant = Environment.GetEnvironmentVariable("BOM_RENDERER_VARIANT");
        bool windowsPlayer = Application.platform == RuntimePlatform.WindowsPlayer;
        bool softwareProfile = BomStreamingPlatformPolicy.SoftwareProfile(variant, windowsPlayer);
        bool validEncoder = BomStreamingPlatformPolicy.ValidEncoder(variant, windowsPlayer,
            encoderMode == VideoEncoderMode.Software, encoderMode == VideoEncoderMode.NvencRequired,
            requireHardwareEncoding, requireHardwareRendering);
        if (!Application.isEditor && BomRendererSettings.Enabled &&
            (!validEncoder || framesPerSecond != 60 ||
             videoResolution != new Vector2Int(1920, 1080)))
            throw new InvalidOperationException("Require 1080p60 H264 with the package's explicit GPU/NVENC or CPU/SOFTWARE policy.");
        uint lowKbps = (uint)lowSimulcastBitrateKbps;
        uint mediumKbps = (uint)mediumSimulcastBitrateKbps;
        try
        {
            if (softwareProfile && livekit_bom_software_simulcast_v1() != 1)
                throw new InvalidOperationException("CPU package requires the matching software simulcast FFI.");
            simulcastNativeReady = livekit_bom_simulcast_v2((uint)framesPerSecond, 854,
                (uint)lowSimulcastHeight, lowKbps, mediumKbps) == 2 && livekit_bom_simulcast_480_contract_v1() == 1;
        }
        catch (EntryPointNotFoundException)
        {
            throw new InvalidOperationException("Native simulcast ABI v2 is missing; refusing ABI v1 downgrade.");
        }
        catch (DllNotFoundException) { }
        if (!simulcastNativeReady)
        {
            throw new InvalidOperationException("Three-layer publication requires the matching BOM simulcast FFI. " +
                "Run setup-vps.sh to build/verify the matching NVENC policy and ABI v2. No layer/software fallback.");
        }
        Diagnostic("Simulcast", "enabled=true nativeReady=" + simulcastNativeReady +
            " high=" + videoResolution.x + "x" + videoResolution.y +
            " medium=1280x720 low=854x480" +
            " fps=" + framesPerSecond + " highKbps=" + bitrateKbps +
            " mediumKbps=" + mediumKbps + " lowKbps=" + lowKbps + " profileAbi=2" +
            " requestedLowHeight=" + lowSimulcastHeight +
            "; configured only; outbound per-RID stats must verify actual layers.");
    }
}
