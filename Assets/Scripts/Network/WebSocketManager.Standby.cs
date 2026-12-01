using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class WebSocketManager
{
    private readonly BomRendererSession _bomSession = new BomRendererSession();
    private volatile object _bomSubscribedSocket;
    private int _bomConnectionReset;
    private object _bomHeartbeatInFlight;
    private LiveKitPublisher _bomPublisher;
    private double _bomNextPublisherSearch;
    public bool IsRendererSubscribed => BomRendererSettings.Enabled && IsConnected() &&
        ReferenceEquals(_bomSubscribedSocket, _ws);

    private void RefreshBomSession()
    {
        double now = Time.realtimeSinceStartupAsDouble;
        if (!_bomPublisher && now >= _bomNextPublisherSearch)
        {
            _bomNextPublisherSearch = now + 1;
            _bomPublisher = FindFirstObjectByType<LiveKitPublisher>();
        }
        if (System.Threading.Interlocked.Exchange(ref _bomConnectionReset, 0) != 0)
            _bomSession.Connection(null, false, now, 0, null);
        _bomSession.Connection(IsConnected() ? _ws : null, IsRendererSubscribed,
            Time.realtimeSinceStartupAsDouble, _bomPublisher ? _bomPublisher.SubmittedVideoFrames : 0,
            _bomPublisher ? _bomPublisher.VideoSubmissionSource : null);
    }

    private void ApplyBomRole(JObject payload)
    {
        string role = payload?.Value<string>("renderer");
        _bomSession.Role(role);
        if (!_bomSession.IsPrimary) _bomSignals.Clear();
        Debug.Log("[BOM] Renderer role=" + (_bomSession.IsPrimary ? "YOU" : "OTHER") +
            " rendererId=" + (BomRendererSettings.RendererId ?? ""));
    }

    private void TickBomHeartbeat()
    {
        if (!BomRendererSettings.Enabled) return;
        RefreshBomSession();
        if (ReferenceEquals(_bomHeartbeatInFlight, _ws)) return;
        if (!_bomSession.Heartbeat(Time.realtimeSinceStartupAsDouble,
            _bomPublisher ? _bomPublisher.SubmittedVideoFrames : 0,
            _bomPublisher ? _bomPublisher.VideoSubmissionSource : null, out double fps)) return;
        _ = EmitBomHeartbeat(fps, _bomPublisher && _bomPublisher.IsPublishing);
    }

    private async Task EmitBomHeartbeat(double fps, bool publishing)
    {
        var socket = _ws;
        _bomHeartbeatInFlight = socket;
        try
        {
            if (IsRendererSubscribed)
                await socket.EmitAsync("meme_battle_renderer_heartbeat", new { fps, publishing });
        }
        catch (Exception) { EnqueueError("HEARTBEAT_SEND_FAILED", "Renderer heartbeat interrupted."); }
        finally
        {
            if (ReferenceEquals(_bomHeartbeatInFlight, socket)) _bomHeartbeatInFlight = null;
        }
    }
}
