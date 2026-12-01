using System;

internal static partial class Program
{
    private static void TelemetryContract()
    {
        var values = new StreamingDistribution();
        Check(double.IsNaN(values.Percentile(.95)), "Empty percentile must be unavailable.");
        for (int i = 1; i <= 100; i++) values.Add(i);
        Check(values.Count == 100 && values.Percentile(.5) == 50 && values.Percentile(.95) == 95 &&
            values.Percentile(.99) == 99, "Latency percentiles are incorrect.");
        values.Add(double.NaN);
        values.Add(-1);
        values.Add(double.PositiveInfinity);
        Check(values.Count == 100, "Invalid metrics polluted the histogram.");
        values.Add(1500);
        Check(values.Percentile(1) == 1500, "Overflow latency was hidden/clamped.");
        values.Reset();
        Check(values.Count == 0 && values.Total == 0 && double.IsNaN(values.Percentile(.99)),
            "Distribution retained an old measurement window.");
        for (int i = 0; i < 1000; i++) values.Add(i % 20);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100000; i++) values.Add(i % 20);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0, "Recording latency allocated managed memory: " + allocated);
        Console.WriteLine("PASS: telemetry histogram/invalid input/overflow/reset and allocation checks.");
    }
}
