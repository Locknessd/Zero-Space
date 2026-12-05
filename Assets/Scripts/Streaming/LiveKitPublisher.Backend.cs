using System;
using System.Runtime.InteropServices;
using LiveKit.Proto;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    public enum VideoEncoderMode { Auto, Software, NvencRequired }
    [SerializeField] private VideoEncoderMode encoderMode = VideoEncoderMode.Auto;
    private bool _autoSoftwareLatched;
    private ulong _nativeFailureBaseline;
    private double _nextNativeEncoderCheck;

    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_nvenc_v1();
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_encoder_policy_v1();
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong livekit_bom_nvenc_failures_v1();

    internal static VideoEncoderMode ParseEncoderMode(string value, string legacyStrict, VideoEncoderMode fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;
        switch (value.Trim().ToUpperInvariant())
        {
            case "NVENC_REQUIRED": return VideoEncoderMode.NvencRequired;
            case "SOFTWARE": return VideoEncoderMode.Software;
            case "AUTO": return VideoEncoderMode.Auto;
            case "NVENC": return legacyStrict == "1" ? VideoEncoderMode.NvencRequired : VideoEncoderMode.Auto;
            default: throw new InvalidOperationException("LIVEKIT_VIDEO_ENCODER must be NVENC_REQUIRED, AUTO or SOFTWARE.");
        }
    }

    internal static VideoEncoderBackend SelectEncoderBackend(VideoEncoderMode mode, uint capability, uint policy,
        bool softwareLatched)
    {
        if (mode == VideoEncoderMode.Software) return VideoEncoderBackend.EncoderBackendSoftware;
        bool available = capability == 3 && policy == 1;
        if (mode == VideoEncoderMode.NvencRequired && !available)
            throw new EncoderRequirementFailure("NVENC_REQUIRED cannot start: matching native policy, compiled " +
                "NVIDIA backend and a successful SDK NVENC session probe are required. Run VM preflight/setup.");
        return available && (mode != VideoEncoderMode.Auto || !softwareLatched) ?
            VideoEncoderBackend.EncoderBackendNvenc :
            VideoEncoderBackend.EncoderBackendSoftware;
    }

    private void ApplyEncoderConfiguration()
    {
        if (readEnvironmentVariables)
            encoderMode = ParseEncoderMode(Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_ENCODER"),
                Environment.GetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE"), encoderMode);
        requireHardwareEncoding = encoderMode == VideoEncoderMode.NvencRequired;
        encoderBackend = encoderMode == VideoEncoderMode.Software ? VideoEncoderBackend.EncoderBackendSoftware :
            encoderMode == VideoEncoderMode.NvencRequired ? VideoEncoderBackend.EncoderBackendNvenc :
            VideoEncoderBackend.EncoderBackendAuto;
        // Native factory guard is independent of SDK preferences, which can otherwise fall back.
        Environment.SetEnvironmentVariable("LIVEKIT_BOM_NVENC_REQUIRED", requireHardwareEncoding ? "1" : "0");
        Environment.SetEnvironmentVariable("LIVEKIT_PREFERRED_HW_ENCODER",
            encoderMode == VideoEncoderMode.Software ? null : "nvenc");
    }

    private void PrepareEncoderBackend()
    {
        uint capability = 0;
        uint policy = 0;
        bool probed = false;
        if (encoderMode != VideoEncoderMode.Software && !_autoSoftwareLatched)
        {
            try
            {
                policy = livekit_bom_encoder_policy_v1();
                capability = livekit_bom_nvenc_v1();
                probed = true;
            }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
        }
        encoderBackend = SelectEncoderBackend(encoderMode, capability, policy, _autoSoftwareLatched);
        _nativeFailureBaseline = ReadNativeEncoderFailures();
        _nextNativeEncoderCheck = Time.realtimeSinceStartupAsDouble + 1;
        Diagnostic("Encoder.Selected", "mode=" + encoderMode + " selected=" + encoderBackend +
            " selectedBackend=" + encoderBackend +
            " nvencCompiled=" + (probed ? ((capability & 1) != 0).ToString() : "not-probed") +
            " sdkSessionAvailable=" + (probed ? ((capability & 2) != 0).ToString() : "not-probed") +
            " nativePolicy=" + policy + "; active hardware encoding remains unverified until encoded-frame stats.");
        if (encoderMode == VideoEncoderMode.Auto && encoderBackend == VideoEncoderBackend.EncoderBackendSoftware)
            Debug.LogWarning("[LiveKitPublisher] AUTO explicitly selected OpenH264 software fallback. " +
                "NVENC is unavailable, the matching native policy is absent, or a previous NVENC init failed.");
    }

    private static ulong ReadNativeEncoderFailures()
    {
        try { return livekit_bom_nvenc_failures_v1(); }
        catch (EntryPointNotFoundException) { return 0; }
        catch (DllNotFoundException) { return 0; }
    }

    private void MonitorNativeEncoderFailures(double now)
    {
        if (encoderBackend == VideoEncoderBackend.EncoderBackendSoftware || now < _nextNativeEncoderCheck) return;
        _nextNativeEncoderCheck = now + 1;
        ulong failures = ReadNativeEncoderFailures();
        if (failures <= _nativeFailureBaseline) return;
        _nativeFailureBaseline = failures;
        if (encoderMode == VideoEncoderMode.NvencRequired)
        {
            _encoderRequirementFailure = "NVENC_REQUIRED: native H264 initialization failed; see logs/Native.log. " +
                "Software fallback is refused; battle and Socket.IO continue.";
            ReportError(_encoderRequirementFailure);
        }
        else
        {
            _autoSoftwareLatched = true;
            Debug.LogWarning("[LiveKitPublisher] AUTO: native NVENC initialization failed. Closing this session " +
                "before reconnecting with OpenH264; no parallel/duplicate tracks are created.");
        }
        _videoSource?.Stop();
        _connectionLost = true;
    }
}
