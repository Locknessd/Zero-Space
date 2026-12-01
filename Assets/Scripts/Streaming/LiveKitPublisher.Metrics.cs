using System;

public sealed partial class LiveKitPublisher
{
    private StreamingRuntimeDiagnostics _runtimeMetrics;
    private bool _runtimeMetricsFailed;
    private LiveKitFrameSource _metricsSource;
    private int _captureSourceEpoch;
    private BattleVfxPlayer _metricsVfx;
    private long _windowBusy;
    private long _windowSchedule;
    private long _windowStale;
    private long _windowSuperseded;
    private long _windowErrors;
    private long _windowStalls;
    private long _windowSubmitFailures;
    private long _windowAudioOverflow;
    private long _windowAudioStale;
    private long _windowCreated;
    private long _windowReused;
    private readonly StreamingDistribution _audioPumpLatency = new StreamingDistribution();

    private void ObserveRuntimeMetrics(double interval)
    {
        if (!_runtimeMetricsFailed)
        {
            try
            {
                if (_runtimeMetrics == null) _runtimeMetrics = new StreamingRuntimeDiagnostics();
                _runtimeMetrics.Observe(interval, collectFrameTimings);
            }
            catch (Exception exception)
            {
                _runtimeMetrics?.Dispose();
                _runtimeMetrics = null;
                _runtimeMetricsFailed = true;
                Diagnostic("Metrics.Unavailable", "Optional runtime metrics disabled: " + exception.GetType().Name);
            }
        }
        BomVfxTelemetry.Observe(UnityEngine.Time.realtimeSinceStartupAsDouble, interval);
    }

    private string AdditionalMetrics(double seconds)
    {
        if (!_metricsVfx) _metricsVfx = UnityEngine.Object.FindFirstObjectByType<BattleVfxPlayer>();
        bool changed = !ReferenceEquals(_metricsSource, _videoSource);
        if (changed)
        {
            _metricsSource = _videoSource;
            _windowStale = _windowSuperseded = _windowErrors = _windowStalls = _windowSubmitFailures = 0;
        }
        string fields = " windowSeconds=" + Number(seconds) + " captureSourceEpoch=" + _captureSourceEpoch +
            " runtimeMetricsStatus=" + (_runtimeMetricsFailed ? "unavailable" : "enabled") +
            " dropCounters=cumulative_and_window" +
            " busyDropsWindow=" + Delta(_busyDrops, _windowBusy) +
            " scheduleDropsWindow=" + Delta(_scheduleDrops, _windowSchedule) +
            " staleDropsWindow=" + Delta(_videoSource?.StaleDrops ?? 0, _windowStale) +
            " supersededDropsWindow=" + Delta(_videoSource?.SupersededDrops ?? 0, _windowSuperseded) +
            " readbackErrorsWindow=" + Delta(_videoSource?.ReadbackErrors ?? 0, _windowErrors) +
            " readbackStallsWindow=" + Delta(_videoSource?.ReadbackStalls ?? 0, _windowStalls) +
            " readbackStallThresholdMs=100" +
            " ffiSubmitFailuresWindow=" + Delta(_videoSource?.SubmitFailures ?? 0, _windowSubmitFailures) +
            " audioOverflowFramesWindow=" + Delta(_audioBuffer?.OverflowFrames ?? 0, _windowAudioOverflow) +
            " audioStaleFramesWindow=" + Delta(_audioBuffer?.StaleFrames ?? 0, _windowAudioStale) +
            " vfxInstancesCreatedWindow=" + Delta(BomVfxTelemetry.InstancesCreated, _windowCreated) +
            " vfxInstancesReusedWindow=" + Delta(BomVfxTelemetry.InstancesReused, _windowReused) +
            " vfxPhase=" + BomVfxTelemetry.Phase + " vfxMove=" + BomVfxTelemetry.Label +
            " vfxPhaseScope=animationTimeline vfxActiveSnapshot=" +
            (_metricsVfx ? _metricsVfx.ActiveEffectCount.ToString() : "n/a") +
            " vfxTelemetryDrops=" + BomVfxTelemetry.DroppedMessages +
            (_runtimeMetrics?.Fields() ?? "") + _audioPumpLatency.Fields("audioPump") + NativePipelineMetrics();
        if (_videoSource != null)
            fields += _videoSource.ReadbackLatency.Fields("readback") +
                _videoSource.CaptureAge.Fields("captureToSubmit") + _videoSource.SubmitLatency.Fields("ffiSubmit");
        return fields;
    }

    private static long Delta(long value, long before) => value >= before ? value - before : value;

    private void ResetAdditionalMetrics()
    {
        _windowBusy = _busyDrops;
        _windowSchedule = _scheduleDrops;
        _windowStale = _videoSource?.StaleDrops ?? 0;
        _windowSuperseded = _videoSource?.SupersededDrops ?? 0;
        _windowErrors = _videoSource?.ReadbackErrors ?? 0;
        _windowStalls = _videoSource?.ReadbackStalls ?? 0;
        _windowSubmitFailures = _videoSource?.SubmitFailures ?? 0;
        _windowAudioOverflow = _audioBuffer?.OverflowFrames ?? 0;
        _windowAudioStale = _audioBuffer?.StaleFrames ?? 0;
        _windowCreated = BomVfxTelemetry.InstancesCreated;
        _windowReused = BomVfxTelemetry.InstancesReused;
        _runtimeMetrics?.Reset();
        _videoSource?.ReadbackLatency.Reset();
        _videoSource?.CaptureAge.Reset();
        _videoSource?.SubmitLatency.Reset();
        _audioPumpLatency.Reset();
    }
}
