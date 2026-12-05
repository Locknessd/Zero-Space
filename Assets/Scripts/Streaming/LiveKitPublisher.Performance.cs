using System;
using System.Globalization;
using LiveKit.Proto;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class LiveKitPublisher
{
    public enum StreamingPreset { Custom, HD720p30, HD720p60, FullHD1080p60, QHD1440p60 }
    [Header("Renderer performance")]
    [SerializeField] private StreamingPreset streamingPreset = StreamingPreset.FullHD1080p60;
    [SerializeField] private VideoEncoderBackend encoderBackend = VideoEncoderBackend.EncoderBackendSoftware;
    [SerializeField] private bool manageRenderFrameRate = true;
    [SerializeField] private bool requireHardwareRendering = true;
    [Tooltip("Enforce an actual NVIDIA H264 encoder from WebRTC statistics, not the requested name.")]
    [SerializeField] private bool requireHardwareEncoding;
    [Range(2, 8)] [SerializeField] private int readbackRingSize = 8;
    [Min(20)] [SerializeField] private float maxVideoFrameAgeMilliseconds = 150;
    [Min(5)] [SerializeField] private float performanceLogInterval = 5;
    [SerializeField] private bool collectFrameTimings = true;
    private long _busyDrops;
    private long _scheduleDrops;
    private double _nextPerformanceLog;
    private double _performanceWindow;
    private int _previousRenderFrames;
    private int _previousCollections;
    private long _previousCaptured;
    private long _previousSubmitted;
    private long _previousReadbacks;
    private double _previousReadbackMs;
    private double _previousReadbackBlockingMs;
    private double _captureCopyMilliseconds;
    private double _previousCaptureCopyMilliseconds;
    private double _maxCaptureCopyMilliseconds;
    private double _previousSubmissionMs;
    private double _previousCaptureToSubmitMs;
    private double _maxFrameIntervalMs;
    private int _framesOver20Ms;
    private int _framesOver33Ms;
    private int _frameIntervalSamples;
    private readonly int[] _frameIntervalHistogram = new int[101];
    private int _originalTargetFps;
    private int _originalVSync;
    private bool _ownsFrameSettings;
    private readonly FrameTiming[] _frameTimings = new FrameTiming[1];

    private void ApplyStreamingProfile()
    {
        if (streamingPreset != StreamingPreset.Custom)
        {
            videoResolution = streamingPreset == StreamingPreset.QHD1440p60 ||
                streamingPreset == StreamingPreset.FullHD1080p60 ? new Vector2Int(1920, 1080) : new Vector2Int(1280, 720);
            framesPerSecond = streamingPreset == StreamingPreset.HD720p30 ? 30 : 60;
            bitrateKbps = streamingPreset == StreamingPreset.HD720p30 ? 2000 :
                videoResolution.y == 1080 ? 6500 : 4500;
        }
        if (BomRendererSettings.Enabled && BomRendererQuality.HighRequested)
        {
            videoResolution = new Vector2Int(1920, 1080);
            framesPerSecond = 60;
            bitrateKbps = 6500;
            codec = PublisherCodec.H264;
            collectFrameTimings = true;
        }
        if (readEnvironmentVariables)
        {
            maxReconnectAttempts = ReadInteger("LIVEKIT_MAX_RECONNECT_ATTEMPTS", maxReconnectAttempts, 0, 100000);
            maxReconnectDelaySeconds = ReadInteger("LIVEKIT_MAX_RECONNECT_DELAY_SECONDS",
                (int)maxReconnectDelaySeconds, 1, 300);
            videoResolution.x = ReadInteger("LIVEKIT_VIDEO_WIDTH", videoResolution.x, 2, 7680);
            videoResolution.y = ReadInteger("LIVEKIT_VIDEO_HEIGHT", videoResolution.y, 2, 4320);
            framesPerSecond = ReadInteger("LIVEKIT_VIDEO_FPS", framesPerSecond, 1, 60);
            bitrateKbps = ReadInteger("LIVEKIT_VIDEO_BITRATE_KBPS", bitrateKbps, 100, 50000);
            string requestedCodec = Environment.GetEnvironmentVariable("LIVEKIT_VIDEO_CODEC");
            if (Enum.TryParse(requestedCodec, true, out PublisherCodec selectedCodec)) codec = selectedCodec;
            string audio = Environment.GetEnvironmentVariable("LIVEKIT_AUDIO_ENABLED");
            if (audio != null) publishGameAudio = audio == "1";
            string hardware = Environment.GetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE");
            if (hardware != null)
            {
                requireHardwareRendering = hardware == "1";
                requireHardwareEncoding = hardware == "1";
            }
            // Keep GPU rendering mandatory independently of a permitted software video encoder.
            string hardwareRendering = Environment.GetEnvironmentVariable("LIVEKIT_REQUIRE_HARDWARE_RENDERING");
            if (hardwareRendering != null) requireHardwareRendering = hardwareRendering == "1";
            readbackRingSize = ReadInteger("LIVEKIT_READBACK_RING_SIZE", readbackRingSize, 2, 8);
            maxVideoFrameAgeMilliseconds = ReadInteger("LIVEKIT_MAX_FRAME_AGE_MS",
                (int)maxVideoFrameAgeMilliseconds, 20, 250);
        }
        ApplyEncoderConfiguration();
        codec = PublisherCodec.H264;
        double outputScale = Math.Min(1, Math.Min(1920.0 / videoResolution.x, 1080.0 / videoResolution.y));
        if (outputScale < 1)
        {
            videoResolution = new Vector2Int(Math.Max(2, (int)(videoResolution.x * outputScale) & ~1),
                Math.Max(2, (int)(videoResolution.y * outputScale) & ~1));
            Diagnostic("Profile.Cap", "Output capped at 1920x1080; selected=" + videoResolution);
        }
        ApplySimulcastProfile();
        if (!Application.isEditor && (!streamCamera || !streamCamera.targetTexture))
            Screen.SetResolution(videoResolution.x, videoResolution.y, false);
        if (manageRenderFrameRate && !Application.isEditor)
        {
            _originalTargetFps = Application.targetFrameRate;
            _originalVSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = framesPerSecond;
            _ownsFrameSettings = true;
        }
        Diagnostic("Graphics", "name=" + SystemInfo.graphicsDeviceName + " vendor=" +
            SystemInfo.graphicsDeviceVendor + " type=" + SystemInfo.graphicsDeviceType +
            " memoryMB=" + SystemInfo.graphicsMemorySize + " version=" + SystemInfo.graphicsDeviceVersion +
            " asyncReadback=" + SystemInfo.supportsAsyncGPUReadback + " softwareDetected=" +
            IsSoftwareGraphics(SystemInfo.graphicsDeviceName, SystemInfo.graphicsDeviceVendor));
        Diagnostic("Profile", videoResolution + " runtimeVariant=" +
            (Environment.GetEnvironmentVariable("BOM_RENDERER_VARIANT") ?? "GPU") +
            " captureFps=" + framesPerSecond + " renderTargetFps=" +
            Application.targetFrameRate + " vSync=" + QualitySettings.vSyncCount + " codec=" + codec +
            " requestedMode=" + encoderMode + " requestedEncoder=" + encoderBackend +
            " requireHardwareRendering=" + requireHardwareRendering +
            " requireHardwareEncoding=" + requireHardwareEncoding + " (actual encoder is verified by stats)");
        Diagnostic("Capture.Ring", "slots=" + readbackRingSize + " maxFrameAgeMs=" +
            maxVideoFrameAgeMilliseconds + " format=RGBA_NATIVE_I420_CONVERSION; historical asynchronous capture.");
        ResetPerformanceWindow();
    }

    private static int ReadInteger(string name, int fallback, int minimum, int maximum)
    {
        string value = Environment.GetEnvironmentVariable(name);
        return int.TryParse(value, out int parsed) && parsed >= minimum && parsed <= maximum ? parsed : fallback;
    }

    internal static bool IsSoftwareGraphics(string name, string vendor)
    {
        string identity = ((name ?? "") + " " + (vendor ?? "")).ToLowerInvariant();
        return identity.Contains("llvmpipe") || identity.Contains("softpipe") || identity.Contains("swrast") ||
            identity.Contains("swiftshader") || identity.Contains("software rasterizer") ||
            identity.Contains("microsoft basic render");
    }

    private void ResetPerformanceWindow()
    {
        _performanceWindow = Time.realtimeSinceStartupAsDouble;
        _nextPerformanceLog = _performanceWindow + Math.Max(5, performanceLogInterval);
        _previousRenderFrames = Time.renderedFrameCount;
        _previousCollections = GC.CollectionCount(0);
        _previousCaptured = _previousSubmitted = 0;
        _previousReadbacks = 0;
        _previousReadbackMs = _previousSubmissionMs = _previousCaptureToSubmitMs = 0;
        _previousReadbackBlockingMs = 0;
        _captureCopyMilliseconds = _previousCaptureCopyMilliseconds = _maxCaptureCopyMilliseconds = 0;
        _busyDrops = _scheduleDrops = 0;
        _maxFrameIntervalMs = 0;
        ResetFrameIntervalWindow();
        ResetAdditionalMetrics();
    }

    private void Update()
    {
        if (!_started || _shuttingDown) return;
        double interval = Time.unscaledDeltaTime * 1000;
        _maxFrameIntervalMs = Math.Max(_maxFrameIntervalMs, interval);
        if (interval > 20) _framesOver20Ms++;
        if (interval > 1000.0 / 30) _framesOver33Ms++;
        _frameIntervalHistogram[Math.Min(100, Math.Max(0, (int)Math.Ceiling(interval)))]++;
        _frameIntervalSamples++;
        if (collectFrameTimings) FrameTimingManager.CaptureFrameTimings();
        ObserveRuntimeMetrics(interval);
        try
        {
            long audioStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            PumpGameAudio();
            _audioPumpLatency.Add((System.Diagnostics.Stopwatch.GetTimestamp() - audioStarted) *
                1000.0 / System.Diagnostics.Stopwatch.Frequency);
            UpdateWebRtcStatistics();
            if (Time.realtimeSinceStartupAsDouble >= _nextPerformanceLog) LogPerformanceWindow();
        }
        catch (Exception exception)
        {
            DiagnosticException(exception, "Streaming.Update");
            _connectionLost = true;
        }
    }

    private void LogPerformanceWindow()
    {
        double elapsed = Math.Max(.001, Time.realtimeSinceStartupAsDouble - _performanceWindow);
        long captured = _videoSource?.Captured ?? 0;
        long submitted = _videoSource?.Submitted ?? 0;
        long captures = Math.Max(0, captured - _previousCaptured);
        long sends = Math.Max(0, submitted - _previousSubmitted);
        long readbacks = _videoSource?.ReadbacksCompleted ?? 0;
        double readback = _videoSource?.ReadbackMilliseconds ?? 0;
        double blocking = _videoSource?.ReadbackBlockingMilliseconds ?? 0;
        double submission = _videoSource?.SubmissionMilliseconds ?? 0;
        double age = _videoSource?.CaptureToSubmitMilliseconds ?? 0;
        string timing = "cpuFrameMs=n/a gpuFrameMs=n/a";
        if (collectFrameTimings && FrameTimingManager.GetLatestTimings(1, _frameTimings) > 0)
            timing = "cpuFrameMs=" + (_frameTimings[0].cpuFrameTime > 0
                ? Number(_frameTimings[0].cpuFrameTime) : "n/a") +
                " gpuFrameMs=" + (_frameTimings[0].gpuFrameTime > 0
                    ? Number(_frameTimings[0].gpuFrameTime) : "n/a");
        Debug.Log("[StreamingPerf] utc=" + DateTime.UtcNow.ToString("O") + " renderFps=" +
            Number((Time.renderedFrameCount - _previousRenderFrames) / elapsed) + " captureFps=" +
            Number(captures / elapsed) + " ffiSubmittedFps=" + Number(sends / elapsed) +
            " readbackMs=" + Average(readback - _previousReadbackMs, Math.Max(0, readbacks - _previousReadbacks)) +
            " maxReadbackMs=" + Number(_videoSource?.MaxReadbackMilliseconds ?? 0) +
            " readbackBlockingMs=" + Average(blocking - _previousReadbackBlockingMs, captures) +
            " maxReadbackBlockingMs=" + Number(_videoSource?.MaxReadbackBlockingMilliseconds ?? 0) +
            " captureCopyMs=" + Average(_captureCopyMilliseconds - _previousCaptureCopyMilliseconds, captures) +
            " maxCaptureCopyMs=" + Number(_maxCaptureCopyMilliseconds) +
            " captureToSubmitMs=" + Average(age - _previousCaptureToSubmitMs, sends) +
            " ffiSubmitMs=" + Average(submission - _previousSubmissionMs, sends) +
            " busyDrops=" + _busyDrops + " scheduleDrops=" + _scheduleDrops +
            " staleDrops=" + (_videoSource?.StaleDrops ?? 0) +
            " supersededDrops=" + (_videoSource?.SupersededDrops ?? 0) +
            " readbacksInFlight=" + (_videoSource?.InFlight ?? 0) + " ringSize=" + readbackRingSize +
            " frameFormat=" + (_videoSource?.FrameFormat ?? "n/a") +
            " readbackErrors=" + (_videoSource?.ReadbackErrors ?? 0) +
            " maxFrameIntervalMs=" + Number(_maxFrameIntervalMs) +
            " frameP95Ms=" + FrameIntervalPercentile95() + " framesOver20Ms=" + _framesOver20Ms +
            " framesOver33Ms=" + _framesOver33Ms + " gen0Collections=" +
            (GC.CollectionCount(0) - _previousCollections) + " " + timing +
            " audioQueueMs=" + Number((_audioBuffer?.BufferedFrames ?? 0) * 1000.0 / GameAudioBuffer.Rate) +
            " audioOverflowFrames=" + (_audioBuffer?.OverflowFrames ?? 0) +
            " audioStaleFrames=" + (_audioBuffer?.StaleFrames ?? 0) + " audioCaptureGapEpisodes=" +
            _audioGapEpisodes + " audioPackets=" + _audioPackets + " audioPeak=" +
            Number(_audioBuffer?.Peak ?? 0) + " audioCallbacks=" + (_audioBuffer?.Callbacks ?? 0) +
            " gpuName=" + SystemInfo.graphicsDeviceName + AdditionalMetrics(elapsed));
        BomVfxTelemetry.Flush();
        _performanceWindow = Time.realtimeSinceStartupAsDouble;
        _nextPerformanceLog = _performanceWindow + Math.Max(5, performanceLogInterval);
        _previousRenderFrames = Time.renderedFrameCount;
        _previousCollections = GC.CollectionCount(0);
        _previousCaptured = captured;
        _previousSubmitted = submitted;
        _previousReadbacks = readbacks;
        _previousReadbackMs = readback;
        _previousReadbackBlockingMs = blocking;
        _previousCaptureCopyMilliseconds = _captureCopyMilliseconds;
        _maxCaptureCopyMilliseconds = 0;
        _previousSubmissionMs = submission;
        _previousCaptureToSubmitMs = age;
        _maxFrameIntervalMs = 0;
        ResetFrameIntervalWindow();
        ResetAdditionalMetrics();
    }

    private string FrameIntervalPercentile95()
    {
        if (_frameIntervalSamples == 0) return "n/a";
        int target = (int)Math.Ceiling(_frameIntervalSamples * .95);
        int count = 0;
        for (int i = 0; i < _frameIntervalHistogram.Length; i++)
        {
            count += _frameIntervalHistogram[i];
            if (count >= target) return i == 100 ? ">=100" : i.ToString(CultureInfo.InvariantCulture);
        }
        return "n/a";
    }

    private void ResetFrameIntervalWindow()
    {
        _framesOver20Ms = _framesOver33Ms = _frameIntervalSamples = 0;
        Array.Clear(_frameIntervalHistogram, 0, _frameIntervalHistogram.Length);
    }

    private static string Number(double number) => number.ToString("0.00", CultureInfo.InvariantCulture);
    private static string Average(double total, long count) => count > 0 ? Number(total / count) : "n/a";

    private void RestoreFrameSettings()
    {
        _runtimeMetrics?.Dispose();
        _runtimeMetrics = null;
        if (!_ownsFrameSettings) return;
        Application.targetFrameRate = _originalTargetFps;
        QualitySettings.vSyncCount = _originalVSync;
        _ownsFrameSettings = false;
    }
}
