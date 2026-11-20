using System;
using LiveKit.Proto;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    private sealed class EncoderRequirementFailure : InvalidOperationException
    {
        public EncoderRequirementFailure(string message) : base(message) { }
    }

    private string _encoderRequirementFailure;
    private double _encoderEvidenceStarted;
    private bool _softwareEncoderFallbackLogged;
    private bool NvencRequired => requireHardwareEncoding;

    // This exact name is returned by the pinned native NVIDIA H264 encoder, including wrapper prefixes.
    internal static string ClassifyEncoder(string implementation, string mime, bool? powerEfficient)
    {
        string name = (implementation ?? "").ToLowerInvariant();
        string type = (mime ?? "").ToLowerInvariant();
        if (type.Length > 0 && type != "video/h264") return "false";
        if (powerEfficient == false || name.Contains("libvpx") || name.Contains("openh264") ||
            name.Contains("x264") || name.Contains("libaom") || name.Contains("software")) return "false";
        bool nvidia = name.Contains("nvidia h264 encoder") || name.Contains("nvenc");
        return nvidia && type == "video/h264" ? "true" : "unknown";
    }

    private void ValidateEncoderEvidence(string implementation, string mime, bool? efficient, bool hasEncoded)
    {
        if (_encoderRequirementFailure != null) return;
        if (!hasEncoded && string.IsNullOrEmpty(implementation)) return;
        string evidence = ClassifyEncoder(implementation, mime, efficient);
        if (!NvencRequired)
        {
            if (hasEncoded && evidence == "false" && !_softwareEncoderFallbackLogged &&
                encoderBackend != VideoEncoderBackend.EncoderBackendSoftware)
            {
                _softwareEncoderFallbackLogged = true;
                Debug.LogWarning("[LiveKitPublisher] GPU encoder requested but CPU fallback is active: " +
                    SanitizeDiagnostic(implementation ?? "n/a") + ". Video continues; 1080p60 is not verified. " +
                    "Check CUDA/NVENC driver access and the native encoder build.");
            }
            return;
        }
        if (evidence == "true")
        {
            _encoderEvidenceStarted = 0;
            return;
        }
        if (evidence == "unknown")
        {
            if (!hasEncoded) return; // No subscriber/encoded frames is not proof of encoder failure.
            if (_encoderEvidenceStarted == 0) _encoderEvidenceStarted = Time.realtimeSinceStartupAsDouble;
            if (Time.realtimeSinceStartupAsDouble - _encoderEvidenceStarted < 20) return;
        }
        _encoderRequirementFailure = "Required NVIDIA H264 NVENC is " +
            (evidence == "false" ? "not active" : "unverified after 20s of encoding") +
            "; encoder=" + SanitizeDiagnostic(implementation ?? "n/a") + " codec=" + (mime ?? "n/a") +
            ". Publisher stopped; battle and Socket.IO continue. Fix host/SDK and reconnect explicitly.";
        _videoSource?.Stop();
        ReportError(_encoderRequirementFailure);
        _connectionLost = true;
    }
}
