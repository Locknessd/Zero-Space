using System;
using System.Diagnostics;
using LiveKit;
using LiveKit.Proto;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bounded, independently owned GPU readbacks. Submit only the newest completed frame.</summary>
internal sealed class LiveKitFrameSource : TextureVideoSource
{
    private sealed class Slot
    {
        public NativeArray<byte> Buffer;
        public RenderTexture Texture;
        public Action<AsyncGPUReadbackRequest> Completed;
        public long RequestedAt;
        public long Sequence;
        public long TimestampUs;
        public int State; // 0 free, 1 GPU owns buffer/texture, 2 ready for CPU submission.
    }

    private readonly Slot[] slots;
    private readonly long epochUs;
    private readonly long clockOrigin;
    private long sequence;
    private long lastSubmittedSequence;
    private long captureTimestampUs;
    private int cursor;
    private int inFlight;
    private bool releasing;
    public long Captured { get; private set; }
    public long Submitted { get; private set; }
    public long StaleDrops { get; private set; }
    public long SupersededDrops { get; private set; }
    public long ReadbackErrors { get; private set; }
    public long ReadbacksCompleted { get; private set; }
    public double ReadbackMilliseconds { get; private set; }
    public double MaxReadbackMilliseconds { get; private set; }
    public double ReadbackBlockingMilliseconds { get; private set; }
    public double MaxReadbackBlockingMilliseconds { get; private set; }
    public double SubmissionMilliseconds { get; private set; }
    public double CaptureToSubmitMilliseconds { get; private set; }
    public readonly StreamingDistribution ReadbackLatency = new StreamingDistribution();
    public readonly StreamingDistribution CaptureAge = new StreamingDistribution();
    public readonly StreamingDistribution SubmitLatency = new StreamingDistribution();
    public long ReadbackStalls { get; private set; }
    public long SubmitFailures { get; private set; }
    public int InFlight => inFlight;
    public int Capacity => slots.Length;
    public string FrameFormat => "RGBA_NATIVE_I420_CONVERSION";
    public int ReadbackBytes => checked(GetWidth() * GetHeight() * 4);
    public bool Busy
    {
        get
        {
            foreach (var slot in slots)
                if (slot.State == 0) return false;
            return true;
        }
    }

    public LiveKitFrameSource(Texture texture, int capacity = 8) : base(texture)
    {
        clockOrigin = Stopwatch.GetTimestamp();
        epochUs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000;
        _bufferType = VideoBufferType.Rgba;
        slots = new Slot[Math.Max(2, Math.Min(8, capacity))];
        try
        {
            for (int index = 0; index < slots.Length; index++)
            {
                var slot = new Slot();
                slots[index] = slot;
                slot.Buffer = new NativeArray<byte>(checked(GetWidth() * GetHeight() * 4), Allocator.Persistent);
                slot.Texture = new RenderTexture(GetWidth(), GetHeight(), 0, RenderTextureFormat.ARGB32)
                {
                    name = "LiveKit readback slot " + index,
                    antiAliasing = 1,
                    useMipMap = false,
                    autoGenerateMips = false
                };
                slot.Completed = request => OnCompleted(slot, request);
                if (!slot.Texture.Create())
                    throw new InvalidOperationException("Cannot allocate LiveKit readback ring texture.");
            }
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool Capture()
    {
        if (_disposed || !_playing || releasing || Busy) return false;
        ReadBuffer();
        return true;
    }

    protected override bool ReadBuffer()
    {
        if (_disposed || !_playing || releasing) return false;
        Slot slot = null;
        for (int offset = 0; offset < slots.Length; offset++)
        {
            int index = (cursor + offset) % slots.Length;
            if (slots[index].State != 0) continue;
            slot = slots[index];
            cursor = (index + 1) % slots.Length;
            break;
        }
        if (slot == null) return false;
        slot.RequestedAt = Stopwatch.GetTimestamp();
        slot.TimestampUs = epochUs + (long)((slot.RequestedAt - clockOrigin) * 1000000.0 / Stopwatch.Frequency);
        slot.Sequence = ++sequence;
        slot.State = 1;
        inFlight++;
        long started = Stopwatch.GetTimestamp();
        try
        {
            // Each pending request owns its RT and buffer until completion. Preserve SDK orientation.
            Graphics.Blit(Texture, slot.Texture, new Vector2(1, -1), new Vector2(0, 1));
            AsyncGPUReadback.RequestIntoNativeArray(ref slot.Buffer, slot.Texture, 0,
                TextureFormat.RGBA32, slot.Completed);
            Captured++;
        }
        catch
        {
            slot.State = 0;
            inFlight--;
            throw;
        }
        finally
        {
            // CPU time in Blit + request submission, distinct from asynchronous completion latency.
            double blocking = MillisecondsSince(started);
            ReadbackBlockingMilliseconds += blocking;
            MaxReadbackBlockingMilliseconds = Math.Max(MaxReadbackBlockingMilliseconds, blocking);
        }
        return false;
    }

    private void OnCompleted(Slot slot, AsyncGPUReadbackRequest request)
    {
        inFlight--;
        if (releasing)
        {
            Release(slot);
            return;
        }
        double elapsed = MillisecondsSince(slot.RequestedAt);
        ReadbacksCompleted++;
        ReadbackMilliseconds += elapsed;
        MaxReadbackMilliseconds = Math.Max(MaxReadbackMilliseconds, elapsed);
        ReadbackLatency.Add(elapsed);
        if (elapsed >= 100) ReadbackStalls++;
        if (request.hasError)
        {
            ReadbackErrors++;
            slot.State = 0;
        }
        else slot.State = 2;
    }

    public bool SubmitReady(double maxAgeMilliseconds)
    {
        if (_disposed || !_playing || releasing) return false;
        Slot newest = null;
        foreach (var slot in slots)
        {
            if (slot.State != 2) continue;
            if (slot.Sequence <= lastSubmittedSequence || MillisecondsSince(slot.RequestedAt) > maxAgeMilliseconds)
            {
                StaleDrops++;
                slot.State = 0;
            }
            else if (newest == null || slot.Sequence > newest.Sequence) newest = slot;
        }
        if (newest == null) return false;
        foreach (var slot in slots)
        {
            if (slot.State != 2 || slot == newest) continue;
            SupersededDrops++;
            slot.State = 0;
        }
        double age = MillisecondsSince(newest.RequestedAt);
        long started = Stopwatch.GetTimestamp();
        // FFI copies raw frame data synchronously; this alias must not outlive SendFrame.
        _captureBuffer = newest.Buffer;
        captureTimestampUs = newest.TimestampUs;
        _requestPending = true;
        try
        {
            if (!SendFrame())
            {
                SubmitFailures++;
                return false;
            }
            lastSubmittedSequence = newest.Sequence;
            double submitMs = MillisecondsSince(started);
            SubmissionMilliseconds += submitMs;
            CaptureToSubmitMilliseconds += age;
            CaptureAge.Add(age);
            SubmitLatency.Add(submitMs);
            Submitted++;
            return true;
        }
        finally
        {
            _captureBuffer = default;
            _requestPending = false;
            newest.State = 0;
        }
    }

    protected override long GetCaptureTimestampUs() => captureTimestampUs;

    private static double MillisecondsSince(long started) =>
        (Stopwatch.GetTimestamp() - started) * 1000.0 / Stopwatch.Frequency;

    protected override void Dispose(bool disposing)
    {
        if (_disposed) return;
        if (disposing)
        {
            Stop();
            releasing = true;
            // Pending slots release in their own GPU callback; reconnect never waits for the GPU.
            if (slots != null)
                foreach (var slot in slots)
                    if (slot != null && slot.State != 1) Release(slot);
            _captureBuffer = default;
        }
        base.Dispose(disposing);
    }

    private static void Release(Slot slot)
    {
        if (slot.Buffer.IsCreated) slot.Buffer.Dispose();
        if (slot.Texture)
        {
            slot.Texture.Release();
            if (Application.isPlaying) UnityEngine.Object.Destroy(slot.Texture);
            else UnityEngine.Object.DestroyImmediate(slot.Texture);
            slot.Texture = null;
        }
        slot.State = 0;
    }
}
