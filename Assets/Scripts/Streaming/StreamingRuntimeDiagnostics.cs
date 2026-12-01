using System;
using Unity.Profiling;
using UnityEngine;

/// <summary>Observes completed CPU/GPU timings; never waits for GPU work.</summary>
internal sealed class StreamingRuntimeDiagnostics : IDisposable
{
    public readonly StreamingDistribution Frames = new StreamingDistribution();
    private readonly StreamingDistribution main = new StreamingDistribution();
    private readonly StreamingDistribution render = new StreamingDistribution();
    private readonly StreamingDistribution gpu = new StreamingDistribution();
    private readonly FrameTiming[] timings = new FrameTiming[4];
    private ulong lastFrameTimestamp;
    private ProfilerRecorder allocations;
    private long allocationTotal;
    private long allocationMaximum;
    private int allocationSamples;
    private bool mainAllocationCounter;
    private long previousMainAllocated;

    public StreamingRuntimeDiagnostics()
    {
        try { allocations = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1); }
        catch (Exception) { allocations = default; }
        if (!allocations.Valid)
        {
            try
            {
                long baseline = GC.GetAllocatedBytesForCurrentThread();
                var probe = new byte[32];
                GC.KeepAlive(probe);
                previousMainAllocated = GC.GetAllocatedBytesForCurrentThread();
                mainAllocationCounter = previousMainAllocated > baseline;
            }
            catch (Exception) { mainAllocationCounter = false; }
        }
    }

    public void Observe(double frameMilliseconds, bool frameTimings)
    {
        Frames.Add(frameMilliseconds);
        if (allocations.Valid && allocations.Count > 0)
        {
            Allocation(Math.Max(0, allocations.LastValue));
        }
        else if (mainAllocationCounter)
        {
            long current = GC.GetAllocatedBytesForCurrentThread();
            Allocation(Math.Max(0, current - previousMainAllocated));
            previousMainAllocated = current;
        }
        if (!frameTimings) return;
        uint count = FrameTimingManager.GetLatestTimings((uint)timings.Length, timings);
        for (int i = (int)count - 1; i >= 0; i--)
        {
            var timing = timings[i];
            if (timing.frameStartTimestamp == 0 || timing.frameStartTimestamp <= lastFrameTimestamp) continue;
            lastFrameTimestamp = timing.frameStartTimestamp;
            if (timing.cpuMainThreadFrameTime > 0) main.Add(timing.cpuMainThreadFrameTime);
            if (timing.cpuRenderThreadFrameTime > 0) render.Add(timing.cpuRenderThreadFrameTime);
            if (timing.gpuFrameTime > 0) gpu.Add(timing.gpuFrameTime);
        }
    }

    public string Fields()
    {
        return Frames.Fields("renderFrame") + main.Fields("cpuMain") + render.Fields("cpuRender") +
            gpu.Fields("gpu") + " gcAllocScope=" + (allocationSamples == 0 ? "unavailable" :
                mainAllocationCounter ? "MainThreadBetweenUpdates" : "UnityFrameCounter") +
            " gcAllocBytesPerFrame=" + StreamingDistribution.Number(allocationSamples > 0
                ? allocationTotal / (double)allocationSamples : double.NaN) +
            " gcAllocMaxBytes=" + (allocationSamples > 0 ? allocationMaximum.ToString() : "n/a");
    }

    private void Allocation(long bytes)
    {
        allocationTotal += bytes;
        allocationMaximum = Math.Max(allocationMaximum, bytes);
        allocationSamples++;
    }

    public void Reset()
    {
        Frames.Reset();
        main.Reset();
        render.Reset();
        gpu.Reset();
        allocationTotal = allocationMaximum = 0;
        allocationSamples = 0;
    }

    public void Dispose()
    {
        if (allocations.Valid) allocations.Dispose();
    }
}
