using System;
using System.Diagnostics;
using System.Threading;

/// <summary>One DSP producer/main-thread consumer. Fixed 48 kHz stereo storage; no DSP allocation.</summary>
public sealed class GameAudioBuffer
{
    public const int Rate = 48000;
    public const int Channels = 2;
    public const int PacketFrames = 480;
    private readonly float[] samples;
    private readonly int capacity;
    private long written;
    private long read;
    private long callbacks;
    private long overflow;
    private long callbackTicks;
    private long outputFrames;
    private long stale;
    private int inputRate;
    private double nextPosition;
    private long inputPosition;
    private float previousLeft;
    private float previousRight;
    private float peak;
    public int BufferedFrames => (int)Math.Max(0, Volatile.Read(ref written) - Volatile.Read(ref read));
    public long Callbacks => Volatile.Read(ref callbacks);
    public long OverflowFrames => Volatile.Read(ref overflow);
    public long StaleFrames => stale;
    public long LastCallbackTicks => Volatile.Read(ref callbackTicks);
    public long OutputFrames => Volatile.Read(ref outputFrames);
    public int InputRate => Volatile.Read(ref inputRate);
    public float Peak => Volatile.Read(ref peak);

    public GameAudioBuffer(int capacityMilliseconds = 100)
    {
        capacity = Math.Max(PacketFrames * 2, Rate * capacityMilliseconds / 1000);
        samples = new float[capacity * Channels];
    }

    // Only the Unity audio thread calls Write. data is borrowed and never changed or retained.
    public void Write(float[] data, int channels, int sampleRate)
    {
        if (data == null || channels < 1 || channels > 8 || sampleRate < 8000 || sampleRate > 192000) return;
        Volatile.Write(ref callbackTicks, Stopwatch.GetTimestamp());
        callbacks++;
        if (inputRate != sampleRate)
        {
            inputRate = sampleRate;
            nextPosition = 0;
            inputPosition = 0;
            previousLeft = previousRight = 0;
        }
        long write = written;
        double step = sampleRate / (double)Rate;
        float blockPeak = 0;
        for (int offset = 0; offset + channels <= data.Length; offset += channels)
        {
            float left = data[offset];
            float right = channels == 1 ? left : data[offset + 1];
            if (channels == 4)
            {
                left += data[offset + 2] * .707f;
                right += data[offset + 3] * .707f;
            }
            else if (channels == 3 || channels == 5)
            {
                left += data[offset + 2] * .707f;
                right += data[offset + 2] * .707f;
                if (channels == 5)
                {
                    left += data[offset + 3] * .707f;
                    right += data[offset + 4] * .707f;
                }
            }
            else if (channels >= 6)
            {
                float center = data[offset + 2] * .707f + data[offset + 3] * .5f;
                left += center + data[offset + 4] * .707f;
                right += center + data[offset + 5] * .707f;
                if (channels == 8)
                {
                    left += data[offset + 6] * .5f;
                    right += data[offset + 7] * .5f;
                }
            }
            if (inputPosition == 0)
            {
                previousLeft = left;
                previousRight = right;
            }
            while (nextPosition <= inputPosition)
            {
                float mix = (float)Math.Max(0, Math.Min(1, nextPosition - (inputPosition - 1)));
                float l = Clamp(previousLeft + (left - previousLeft) * mix);
                float r = Clamp(previousRight + (right - previousRight) * mix);
                blockPeak = Math.Max(blockPeak, Math.Max(Math.Abs(l), Math.Abs(r)));
                if (write - Volatile.Read(ref read) < capacity)
                {
                    int index = (int)(write % capacity) * Channels;
                    samples[index] = l;
                    samples[index + 1] = r;
                    write++;
                }
                else overflow++;
                outputFrames++;
                nextPosition += step;
            }
            previousLeft = left;
            previousRight = right;
            inputPosition++;
        }
        Volatile.Write(ref peak, blockPeak);
        Volatile.Write(ref written, write);
    }

    public bool TryReadPacket(float[] destination, int maxQueuedMilliseconds)
    {
        if (destination == null || destination.Length != PacketFrames * Channels)
            throw new ArgumentException("Audio packet must contain exactly 10 ms of 48 kHz stereo PCM.");
        long write = Volatile.Read(ref written);
        long position = read;
        long maxFrames = Math.Max(PacketFrames, maxQueuedMilliseconds * Rate / 1000);
        if (write - position > maxFrames)
        {
            long skipped = write - position - maxFrames;
            position += skipped;
            stale += skipped;
        }
        if (write - position < PacketFrames) return false;
        int start = (int)(position % capacity) * Channels;
        int first = Math.Min(destination.Length, samples.Length - start);
        Array.Copy(samples, start, destination, 0, first);
        if (first < destination.Length)
            Array.Copy(samples, 0, destination, first, destination.Length - first);
        Volatile.Write(ref read, position + PacketFrames);
        return true;
    }

    private static float Clamp(float value) => float.IsNaN(value) ? 0 : Math.Max(-1, Math.Min(1, value));
}
