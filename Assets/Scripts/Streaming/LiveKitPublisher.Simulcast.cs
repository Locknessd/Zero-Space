using System;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    [Header("Three quality levels (requires BOM native FFI extension)")]
    [SerializeField] private bool enableSimulcast;
    private bool simulcastNativeReady;

    // This is our implemented extension, not an assumed upstream Unity SDK API.
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_simulcast_v1(uint fps, uint lowKbps, uint mediumKbps);

    private void ApplySimulcastProfile()
    {
        if (readEnvironmentVariables)
        {
            string enabled = Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_SIMULCAST");
            if (enabled != null) enableSimulcast = enabled == "1" || enabled.Equals("auto", StringComparison.OrdinalIgnoreCase);
        }
        simulcastNativeReady = false;
        if (!enableSimulcast) return;
        try
        {
            simulcastNativeReady = livekit_bom_simulcast_v1((uint)framesPerSecond,
                (uint)(framesPerSecond <= 30 ? 1000 : 1400),
                (uint)(framesPerSecond <= 30 ? 2500 : 3500)) == 1;
        }
        catch (EntryPointNotFoundException) { }
        catch (DllNotFoundException) { }
        if (!simulcastNativeReady && readEnvironmentVariables && string.Equals(
            Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_SIMULCAST"), "auto", StringComparison.OrdinalIgnoreCase))
        {
            enableSimulcast = false;
            Debug.LogWarning("[LiveKitPublisher] Custom simulcast native extension is absent; keeping the " +
                "configured single layer. Three-quality acceptance is NOT satisfied; see BOM_CONTRACT_UPDATE.md.");
            return;
        }
        Diagnostic("Simulcast", "enabled=true nativeReady=" + simulcastNativeReady +
            " high=" + videoResolution.x + "x" + videoResolution.y +
            " medium=1280x720 low=854x480 fps=" + framesPerSecond +
            " highKbps=" + bitrateKbps + "; outbound per-RID stats must verify actual layers.");
    }
}
