using System;
using System.Globalization;

/// <summary>Platform-specific encoder policy; Windows SOFTWARE never weakens Linux NVENC enforcement.</summary>
internal static class BomStreamingPlatformPolicy
{
    public static bool SoftwareProfile(string variant, bool windowsPlayer) =>
        variant == "CPU" || (windowsPlayer && variant == "WINDOWS");

    public static bool ValidEncoder(string variant, bool windowsPlayer, bool software, bool nvencRequired,
        bool requireHardwareEncoding, bool requireHardwareRendering)
    {
        if (variant == "WINDOWS" && !windowsPlayer) return false;
        if (!SoftwareProfile(variant, windowsPlayer)) return nvencRequired;
        return software && !requireHardwareEncoding && (variant == "WINDOWS" || !requireHardwareRendering);
    }
}

/// <summary>Fixed 0.25 ms buckets; no allocation or sorting when recording a sample.</summary>
internal sealed class StreamingDistribution
{
    private readonly int[] buckets = new int[4097];
    public int Count { get; private set; }
    public double Total { get; private set; }
    public double Maximum { get; private set; }
    public double Minimum { get; private set; } = double.PositiveInfinity;

    public void Add(double milliseconds)
    {
        if (double.IsNaN(milliseconds) || double.IsInfinity(milliseconds) || milliseconds < 0) return;
        int index = milliseconds >= 1024 ? 4096 : (int)Math.Ceiling(milliseconds * 4);
        buckets[index]++;
        Count++;
        Total += milliseconds;
        Maximum = Math.Max(Maximum, milliseconds);
        Minimum = Math.Min(Minimum, milliseconds);
    }

    public double Percentile(double fraction)
    {
        if (Count == 0) return double.NaN;
        int target = Math.Max(1, (int)Math.Ceiling(Count * fraction));
        int accumulated = 0;
        for (int i = 0; i < buckets.Length; i++)
        {
            accumulated += buckets[i];
            if (accumulated >= target) return i == 4096 ? Maximum : i * .25;
        }
        return Maximum;
    }

    public string Fields(string prefix)
    {
        return " " + prefix + "Samples=" + Count + " " + prefix + "P50Ms=" + Number(Percentile(.5)) +
            " " + prefix + "P95Ms=" + Number(Percentile(.95)) +
            " " + prefix + "P99Ms=" + Number(Percentile(.99)) + " " + prefix + "MaxMs=" +
            Number(Count > 0 ? Maximum : double.NaN);
    }

    public string FrameFields()
    {
        return " frames=" + Count + " fpsAvg=" + Number(Count > 0 && Total > 0 ? Count * 1000 / Total : double.NaN) +
            " fpsMin=" + Number(Count > 0 && Maximum > 0 ? 1000 / Maximum : double.NaN) + Fields("frame");
    }

    public void Reset()
    {
        Array.Clear(buckets, 0, buckets.Length);
        Count = 0;
        Total = Maximum = 0;
        Minimum = double.PositiveInfinity;
    }

    internal static string Number(double value) => double.IsNaN(value) ? "n/a" :
        value.ToString("0.00", CultureInfo.InvariantCulture);
}
