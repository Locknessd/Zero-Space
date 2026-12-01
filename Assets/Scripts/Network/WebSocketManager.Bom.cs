using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

public partial class WebSocketManager
{
    private readonly BomEventInbox _bomInbox = new BomEventInbox();
    private float _bomNextReplay;
    private volatile bool _bomAuthFailed;
    private readonly Queue<(string name, string payload, int epoch)> _bomSignals = new Queue<(string, string, int)>();
    private object _bomSendingSocket;
    [Header("BOM diagnostics")]
    [SerializeField] private bool logBomLifecycle = true;
    public bool IsPrimaryRenderer => IsRendererSubscribed && _bomSession.IsPrimary &&
        System.Threading.Volatile.Read(ref _bomConnectionReset) == 0;

    private bool PrepareBomConnection()
    {
        if (!BomRendererSettings.Enabled) return true;
        if (!BomRendererSession.ValidId(BomRendererSettings.RendererId)) return false;
        _serverUrl = BomRendererSettings.SocketUrl;
        _serviceToken = BomRendererSettings.RendererToken;
        emitStartMatchOnConnect = false;
        _autoReconnect = true;
        verboseLogging = false;
        if (!string.IsNullOrWhiteSpace(_serviceToken)) return !_bomAuthFailed;
        _bomAuthFailed = true;
        EnqueueError("SOCKET_AUTH_REQUIRED", "Set BOM_RENDERER_TOKEN or the local renderer configuration.");
        return false;
    }

    private void RegisterBomState()
    {
        var socket = _ws;
        socket.On("meme_battle_renderer_role", response =>
        {
            if (_ws != socket) return;
            try
            {
                var role = ReadSocketPayload(response.ToString());
                _incomingMessages.Enqueue(new JObject {
                    ["type"] = "meme_battle_renderer_role", ["payload"] = role
                }.ToString(Formatting.None));
            }
            catch (Exception) { EnqueueError("ROLE_INVALID", "Invalid renderer role payload."); }
        });
        _ws.On("meme_battle_state", response =>
        {
            try
            {
                var state = ReadSocketPayload(response.ToString());
                _incomingMessages.Enqueue(new JObject {
                    ["type"] = "meme_battle_state", ["snapshot"] = state
                }.ToString(Formatting.None));
            }
            catch (Exception) { EnqueueError("STATE_INVALID", "Invalid renderer state payload."); }
        });
    }

    private void RetainBomMessage(JObject message)
    {
        RefreshBomSession();
        string type = message.Value<string>("type");
        if (type == "meme_battle_renderer_role")
        {
            ApplyBomRole(message["payload"] as JObject);
            return;
        }
        if (type == "meme_battle_snapshot")
        {
            var snapshot = message["snapshot"] as JObject;
            var future = new List<JObject>();
            foreach (string json in _battleMessages)
            {
                var queued = JObject.Parse(json);
                if (queued["event"] is JObject envelope &&
                    envelope.Value<string>("matchId") == snapshot?.Value<string>("matchId") &&
                    envelope.Value<long>("sequence") > (snapshot?.Value<long?>("latestSequence") ?? 0))
                    future.Add(envelope);
            }
            if (!_bomInbox.Checkpoint(snapshot))
            {
                Debug.LogWarning("[BOM] Ignored a stale snapshot; keeping the current match and sequence.");
                return;
            }
            ApplyBomRole(snapshot);
            _currentMatchId = _bomInbox.MatchId;
            _lastReceivedSequence = _bomInbox.Sequence;
            _battleMessages.Clear();
            HasBattleState = true;
            Debug.Log("[BOM] Snapshot renderer=" + (snapshot?.Value<string>("renderer") ?? "WAITING") +
                ", match=" + (_currentMatchId ?? "none") + ", sequence=" + _lastReceivedSequence +
                ", status=" + (snapshot?.Value<string>("status") ?? "WAITING") +
                ", turn=" + (snapshot?.Value<int?>("turnNo") ?? 0) +
                ", action=" + (snapshot?["action"] is JObject active ? active.Value<string>("actionId") : "none"));
            RetainAndNotify(message.ToString(Formatting.None));
            // Snapshot is the current authoritative checkpoint. Replaying earlier actions would
            // replay a battle. Only events newer than its watermark can be applied after it.
            if (message["events"] is JArray history)
                foreach (var envelope in history) _bomInbox.Receive(envelope as JObject);
            foreach (var envelope in future) _bomInbox.Receive(envelope);
        }
        else if (type == "meme_battle_event")
        {
            var envelope = message["event"] as JObject;
            if (logBomLifecycle && envelope != null)
            {
                string name = envelope.Value<string>("eventType");
                if (name == "MATCH_CREATED" || name == "MATCH_STARTED" || name == "TURN_STARTED" ||
                    name == "ACTION_STARTED" || name == "ACTION_ENDED" || name == "MATCH_ENDED")
                    Debug.Log("[BOM RX] " + name + " match=" + envelope.Value<string>("matchId") +
                        " sequence=" + envelope.Value<long?>("sequence"));
            }
            _bomInbox.Receive(envelope);
            if (!_bomSession.IsPrimary && envelope?.Value<string>("eventType") == "MATCH_CREATED")
                _ = SubscribeToMatch("current", 0);
        }
        else if (type == "meme_battle_state")
        {
            // Frequent state updates are observed immediately; they must not grow the scene inbox.
            if (GameManager.Instance != null && GameManager.Instance.IsReadyForBattleEvents)
                GameManager.Instance.ApplyRawMessage(message.ToString(Formatting.None));
        }
        while (_bomInbox.TryDispatch(envelope => RetainAndNotify(new JObject {
            ["type"] = "meme_battle_event", ["event"] = envelope
        }.ToString(Formatting.None)))) { }
        _currentMatchId = _bomInbox.MatchId;
        if (_bomInbox.NeedsReplay && Time.unscaledTime >= _bomNextReplay)
        {
            _bomNextReplay = Time.unscaledTime + 2;
            _ = SubscribeToMatch("current", _lastReceivedSequence);
        }
    }

    private void AcknowledgeBomMessage(string json)
    {
        if (!BomRendererSettings.Enabled) return;
        var message = JObject.Parse(json);
        if (message.Value<string>("type") == "meme_battle_event")
            _lastReceivedSequence = message["event"]?.Value<long?>("sequence") ?? _lastReceivedSequence;
    }

    public void SendRendererSignal(string eventName, string matchId, string actionId, int index = 0)
    {
        if (!IsPrimaryRenderer || _currentMatchId != matchId || string.IsNullOrEmpty(actionId)) return;
        if (eventName != "meme_battle_hit_frame" && eventName != "meme_battle_near_turn_end" &&
            eventName != "meme_battle_animation_ended") throw new ArgumentException("Invalid renderer signal.");
        var payload = new JObject { ["matchId"] = matchId, ["actionId"] = actionId };
        if (eventName == "meme_battle_hit_frame") payload["hitIndex"] = index;
        if (eventName == "meme_battle_animation_ended") payload["finalHitIndex"] = index;
        _bomSignals.Enqueue((eventName, payload.ToString(Formatting.None), _bomSession.Epoch));
        if (!ReferenceEquals(_bomSendingSocket, _ws)) _ = DrainBomSignals();
    }

    private async Task DrainBomSignals()
    {
        var socket = _ws;
        _bomSendingSocket = socket;
        try
        {
            while (_bomSignals.Count > 0 && socket == _ws && IsPrimaryRenderer)
            {
                var signal = _bomSignals.Dequeue();
                if (!_bomSession.CanEmit(signal.epoch)) continue;
                await socket.EmitAsync(signal.name, signal.payload);
                if (logBomLifecycle && signal.name == "meme_battle_animation_ended")
                    Debug.Log("[BOM TX] animation_ended emitted for match=" + _currentMatchId);
            }
        }
        catch (Exception) { EnqueueError("SIGNAL_SEND_FAILED", "Renderer signal interrupted; resync on reconnect."); }
        finally
        {
            if (ReferenceEquals(_bomSendingSocket, socket))
            {
                _bomSignals.Clear();
                _bomSendingSocket = null;
            }
        }
    }
}
