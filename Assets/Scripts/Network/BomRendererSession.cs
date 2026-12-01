using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

/// <summary>Main-thread renderer lease and measured heartbeat window; no target-FPS estimates.</summary>
public sealed class BomRendererSession
{
    private object transport;
    private object frameSource;
    private long frames;
    private double sampledAt;
    public bool IsPrimary { get; private set; }
    public bool Subscribed { get; private set; }
    public int Epoch { get; private set; }

    public static bool ValidId(string id) => string.IsNullOrEmpty(id) ||
        Regex.IsMatch(id, @"\A[A-Za-z0-9_-]{1,32}\z");

    public static string PublisherIdentity(string id)
    {
        if (!ValidId(id)) throw new ArgumentException("Invalid BOM_RENDERER_ID.");
        return "unity-bom-arena-live" + (string.IsNullOrEmpty(id) ? "" : "-" + id);
    }

    public static Dictionary<string, string> Auth(string token, string id)
    {
        if (!ValidId(id)) throw new ArgumentException("Invalid BOM_RENDERER_ID.");
        var auth = new Dictionary<string, string> {
            ["clientType"] = "UNITY_RENDERER", ["serviceToken"] = token
        };
        if (!string.IsNullOrEmpty(id)) auth["rendererId"] = id;
        return auth;
    }

    public void Connection(object current, bool subscribed, double now, long count, object source)
    {
        if (!ReferenceEquals(transport, current))
        {
            transport = current;
            IsPrimary = false;
            Epoch++;
            Subscribed = false;
        }
        bool ready = current != null && subscribed;
        if (ready != Subscribed)
        {
            Subscribed = ready;
            sampledAt = now;
            frames = count;
            frameSource = source;
        }
    }

    public void Role(string role)
    {
        if (role != "YOU" && role != "OTHER") return;
        bool primary = role == "YOU";
        if (primary != IsPrimary) Epoch++;
        IsPrimary = primary;
    }

    public bool CanEmit(int epoch) => Subscribed && IsPrimary && epoch == Epoch;

    public bool Heartbeat(double now, long count, object source, out double fps)
    {
        fps = 0;
        if (!Subscribed || now - sampledAt < 1) return false;
        double elapsed = now - sampledAt;
        if (ReferenceEquals(frameSource, source) && count >= frames)
            fps = (count - frames) / elapsed;
        sampledAt = now;
        frames = count;
        frameSource = source;
        return true;
    }

    public static bool SameAction(string match, string action, string incomingMatch, string incomingAction) =>
        !string.IsNullOrEmpty(match) && !string.IsNullOrEmpty(action) &&
        match == incomingMatch && action == incomingAction;
}
