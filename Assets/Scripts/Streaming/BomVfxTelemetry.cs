using System;
using Unity.Profiling;
using UnityEngine;

/// <summary>Main-thread-only, bounded action/frame correlation. No network or combat decisions.</summary>
internal static class BomVfxTelemetry
{
    internal static readonly ProfilerMarker AdvanceMarker = new ProfilerMarker("BOM.VFX.Advance");
    internal static readonly ProfilerMarker SpawnMarker = new ProfilerMarker("BOM.VFX.Spawn");
    private struct Frame
    {
        public double At;
        public double Milliseconds;
    }
    private static readonly Frame[] history = new Frame[128];
    private static readonly string[] messages = new string[64];
    private static readonly StreamingDistribution before = new StreamingDistribution();
    private static readonly StreamingDistribution during = new StreamingDistribution();
    private static readonly StreamingDistribution after = new StreamingDistribution();
    private static int frameCursor;
    private static int messageRead;
    private static int messageCount;
    private static int owner;
    private static long serial;
    private static double endedAt = double.NegativeInfinity;
    private static string label = "none";
    private static bool afterPending;
    public static long InstancesCreated { get; private set; }
    public static long InstancesReused { get; private set; }
    public static long DroppedMessages { get; private set; }
    public static string Phase => owner != 0 ? "during" : afterPending ? "after" : "idle";
    public static string Label => label;

    public static void Observe(double now, double milliseconds)
    {
        history[frameCursor] = new Frame { At = now, Milliseconds = milliseconds };
        frameCursor = (frameCursor + 1) % history.Length;
        if (owner != 0) during.Add(milliseconds);
        else if (afterPending)
        {
            after.Add(milliseconds);
            if (now - endedAt >= 1) FinishAfter("complete");
        }
    }

    public static void Begin(int source, CombatTripletData move)
    {
        if (owner != 0) End(owner, "replaced");
        if (afterPending) FinishAfter("next-action");
        owner = source;
        serial++;
        label = Safe(move != null ? move.moveName : "unknown");
        double now = Time.realtimeSinceStartupAsDouble;
        before.Reset();
        foreach (var frame in history)
            if (frame.At > now - 1 && frame.At <= now && frame.Milliseconds > 0)
                before.Add(frame.Milliseconds);
        during.Reset();
        after.Reset();
        Queue("[CombatVfx] utc=" + DateTime.UtcNow.ToString("O") + " event=start sequence=" + serial +
            " move=" + label + " weapon=" + (move != null ? move.weapon.ToString() : "unknown") +
            " skill=" + (move != null ? move.skill.ToString() : "unknown"));
        Queue(Window("before", before, "previous-one-second"));
    }

    public static void End(int source, string reason)
    {
        if (owner == 0 || owner != source) return;
        owner = 0;
        endedAt = Time.realtimeSinceStartupAsDouble;
        afterPending = true;
        Queue("[CombatVfx] utc=" + DateTime.UtcNow.ToString("O") + " event=end sequence=" + serial +
            " move=" + label + " reason=" + Safe(reason));
        Queue(Window("during", during, reason));
    }

    private static void FinishAfter(string reason)
    {
        afterPending = false;
        Queue(Window("after", after, reason));
    }

    private static string Window(string phase, StreamingDistribution values, string reason) =>
        "[VfxWindow] utc=" + DateTime.UtcNow.ToString("O") + " sequence=" + serial +
        " move=" + label + " phase=" + phase + " reason=" + Safe(reason) + values.FrameFields();

    private static string Safe(string value)
    {
        if (string.IsNullOrEmpty(value)) return "unknown";
        int length = Math.Min(64, value.Length);
        var characters = new char[length];
        for (int i = 0; i < length; i++)
        {
            char c = value[i];
            characters[i] = c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' ||
                c == '_' || c == '-' || c == '.' ? c : '_';
        }
        return new string(characters);
    }

    private static void Queue(string message)
    {
        if (messageCount == messages.Length)
        {
            messages[messageRead] = null;
            messageRead = (messageRead + 1) % messages.Length;
            messageCount--;
            DroppedMessages++;
        }
        messages[(messageRead + messageCount) % messages.Length] = message;
        messageCount++;
    }

    public static void Flush()
    {
        while (messageCount > 0)
        {
            Debug.Log(messages[messageRead]);
            messages[messageRead] = null;
            messageRead = (messageRead + 1) % messages.Length;
            messageCount--;
        }
    }

    public static void Created() => InstancesCreated++;
    public static void Reused() => InstancesReused++;
}
