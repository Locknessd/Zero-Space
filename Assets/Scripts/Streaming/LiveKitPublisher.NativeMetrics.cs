using System;
using System.Runtime.InteropServices;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern uint livekit_bom_pipeline_metrics_v1();
    [DllImport("livekit_ffi", CallingConvention = CallingConvention.Cdecl)]
    private static extern ulong livekit_bom_pipeline_counter_v1(uint index);
    private readonly ulong[] _nativeCounters = new ulong[4];
    private bool _nativeMetricsPrevious;
    private double _nativeMetricsAt;

    private string NativePipelineMetrics()
    {
        try
        {
            if (livekit_bom_pipeline_metrics_v1() != 1) return " nativePipelineMetrics=unavailable";
            ulong converted = livekit_bom_pipeline_counter_v1(0);
            ulong convertNs = livekit_bom_pipeline_counter_v1(1);
            ulong dispatched = livekit_bom_pipeline_counter_v1(2);
            ulong dispatchNs = livekit_bom_pipeline_counter_v1(3);
            bool valid = _nativeMetricsPrevious && converted >= _nativeCounters[0] &&
                convertNs >= _nativeCounters[1] && dispatched >= _nativeCounters[2] && dispatchNs >= _nativeCounters[3];
            double seconds = Math.Max(.001, Time.realtimeSinceStartupAsDouble - _nativeMetricsAt);
            ulong count = valid ? converted - _nativeCounters[0] : 0;
            ulong sent = valid ? dispatched - _nativeCounters[2] : 0;
            string fields = " nativePipelineMetrics=abi1 nativeConversionFps=" +
                (valid ? Number(count / seconds) : "n/a") + " cpuColorConvertMs=" +
                (count > 0 ? Number((convertNs - _nativeCounters[1]) / (double)count / 1000000) : "n/a") +
                " nativeDispatchFps=" + (valid ? Number(sent / seconds) : "n/a") + " nativeDispatchMs=" +
                (sent > 0 ? Number((dispatchNs - _nativeCounters[3]) / (double)sent / 1000000) : "n/a") +
                " cpuColorConvertLifetimeMaxMs=" + Number(livekit_bom_pipeline_counter_v1(4) / 1000000.0) +
                " nativeDispatchLifetimeMaxMs=" + Number(livekit_bom_pipeline_counter_v1(5) / 1000000.0) +
                " nativeQueueDepth=n/a nativeQueueDelayMs=n/a";
            _nativeCounters[0] = converted;
            _nativeCounters[1] = convertNs;
            _nativeCounters[2] = dispatched;
            _nativeCounters[3] = dispatchNs;
            _nativeMetricsPrevious = true;
            _nativeMetricsAt = Time.realtimeSinceStartupAsDouble;
            return fields;
        }
        catch (EntryPointNotFoundException) { return " nativePipelineMetrics=missing cpuColorConvertMs=n/a"; }
        catch (DllNotFoundException) { return " nativePipelineMetrics=missing cpuColorConvertMs=n/a"; }
    }
}
