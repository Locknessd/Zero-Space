using System;
using System.Threading;
using System.Threading.Tasks;
using LiveKit;
using UnityEngine;

/// <summary>Publishes the running battle without controlling its simulation or backend connection.</summary>
[DisallowMultipleComponent]
[AddComponentMenu("Streaming/LiveKit Publisher")]
public sealed partial class LiveKitPublisher : MonoBehaviour
{
    public enum PublisherState { Disconnected, Connecting, Connected, Publishing, Reconnecting }
    public enum PublisherCodec { VP8, H264 }

    [Header("LiveKit connection (no API secret)")]
    [SerializeField] private string serverUrl = "";
    [SerializeField] private string roomName = "";
    [Tooltip("Editor/development JWT. Prefer a backend token endpoint in production.")]
    [TextArea(2, 4)] [SerializeField] private string accessToken = "";
    [Tooltip("POST endpoint returning participant_token and optionally server_url.")]
    [SerializeField] private string tokenEndpoint = "";
    [Tooltip("Backend must authorize this identity. Empty uses unity-<roomName>.")]
    [SerializeField] private string publisherIdentity = "";
    [SerializeField] private bool readEnvironmentVariables = true;

    [Header("Video")]
    [Tooltip("Defaults to Camera.main. Display capture includes all cameras and overlay UI on display 0.")]
    [SerializeField] private Camera streamCamera;
    [SerializeField] private Vector2Int videoResolution = new Vector2Int(1280, 720);
    [Range(1, 60)] [SerializeField] private int framesPerSecond = 60;
    [Min(100)] [SerializeField] private int bitrateKbps = 6500;
    [SerializeField] private PublisherCodec codec = PublisherCodec.H264;
    [Tooltip("Baseline Y compensation for the existing Linux/OpenGL capture. Windows Direct3D top-origin " +
        "targets are normalized automatically. Toggle only to intentionally invert the source.")]
    [SerializeField] private bool flipVideoVertically = true;

    [Header("Lifecycle")]
    [SerializeField] private bool autoConnect = true;
    [SerializeField] private bool autoReconnect = true;
    [Min(1f)] [SerializeField] private float operationTimeoutSeconds = 30f;
    [Min(1f)] [SerializeField] private float sdkReconnectTimeoutSeconds = 30f;
    [Min(0.1f)] [SerializeField] private float initialReconnectDelaySeconds = 1f;
    [Min(1f)] [SerializeField] private float maxReconnectDelaySeconds = 15f;
    [Tooltip("Maximum consecutive retries. 0 retries indefinitely with a bounded delay.")]
    [Min(0)] [SerializeField] private int maxReconnectAttempts = 0;

    public PublisherState State { get; private set; } = PublisherState.Disconnected;
    public string LastError { get; private set; } = "";
    public string RoomName => roomName;
    public bool IsConnected => _room != null &&
        _room.ConnectionState == LiveKit.Proto.ConnectionState.ConnConnected;
    public bool IsPublishing => IsConnected && _videoPublished && _videoSource != null;
    public long SubmittedVideoFrames => _videoSource?.Submitted ?? 0;
    internal object VideoSubmissionSource => _videoSource;
    public event Action<PublisherState> StateChanged;

    private static LiveKitPublisher _activePublisher;
    private CancellationTokenSource _lifetime;
    private Task _connectionTask;
    private Room _room;
    private bool _started;
    private bool _shuttingDown;
    private bool _wantConnection;
    private bool _connectionLost;
    private bool _sdkReconnecting;
    private bool _videoPublished;
    private double _sdkReconnectStarted;
    private string _tokenAuthorization = "";
    private Coroutine _bomWaitForSubscription;

    private void Start()
    {
        _started = true;
        if (readEnvironmentVariables) ApplyEnvironment();
        if (BomRendererSettings.Enabled)
        {
            if (!BomRendererSession.ValidId(BomRendererSettings.RendererId))
            {
                ReportError("Invalid BOM_RENDERER_ID; publisher not started.");
                return;
            }
            publisherIdentity = BomRendererSettings.PublisherIdentity;
            Configure("", BomRendererSettings.RoomName, backendTokenEndpoint: BomRendererSettings.TokenEndpoint);
            SetTokenEndpointAuthorization("Bearer " + BomRendererSettings.RendererToken);
            autoConnect = true;
            autoReconnect = true;
            maxReconnectAttempts = 0;
            maxReconnectDelaySeconds = 15;
        }
        InitializeDiagnostics();
        ApplyStreamingProfile();
        if (autoConnect) AutoConnectConfiguredPublisher();
    }

    private void OnEnable()
    {
        if (_started && autoConnect) AutoConnectConfiguredPublisher();
    }

    private void AutoConnectConfiguredPublisher()
    {
        if (!BomRendererSettings.Enabled) { Connect(); return; }
        if (_bomWaitForSubscription == null) _bomWaitForSubscription = StartCoroutine(WaitForRendererSubscription());
    }

    private System.Collections.IEnumerator WaitForRendererSubscription()
    {
        while (isActiveAndEnabled && !_shuttingDown)
        {
            if (WebSocketManager.Instance != null && WebSocketManager.Instance.IsRendererSubscribed)
            {
                _bomWaitForSubscription = null;
                Connect();
                yield break;
            }
            yield return null;
        }
        _bomWaitForSubscription = null;
    }

    [ContextMenu("Connect")]
    public void Connect()
    {
        if (!Application.isPlaying || !isActiveAndEnabled || _shuttingDown) return;
        if (BomRendererSettings.Enabled &&
            (WebSocketManager.Instance == null || !WebSocketManager.Instance.IsRendererSubscribed))
        {
            ReportError("BOM publishing requires an active Socket.IO renderer subscription.");
            return;
        }
        _wantConnection = true;
        if (_connectionTask != null && !_connectionTask.IsCompleted) return;
        if (!ReferenceEquals(_activePublisher, null) && !ReferenceEquals(_activePublisher, this))
        {
            ReportError("Another LiveKitPublisher already owns the publisher session in this process.");
            _wantConnection = false;
            return;
        }
        if (!TryValidateConfiguration(out var error))
        {
            ReportError(error);
            _wantConnection = false;
            return;
        }
        _activePublisher = this;
        _lifetime = new CancellationTokenSource();
        _connectionTask = RunConnectionLoopAsync(_lifetime);
        ObserveConnectionTask(_connectionTask);
    }

    [ContextMenu("Disconnect")]
    public void Disconnect()
    {
        DiagnosticLifecycle("Disconnect requested at phase=" + _diagnosticStage);
        if (_bomWaitForSubscription != null) StopCoroutine(_bomWaitForSubscription);
        _bomWaitForSubscription = null;
        _wantConnection = false;
        _lifetime?.Cancel();
        ReleaseSession();
        SetState(PublisherState.Disconnected);
    }

    /// <summary>Await this before changing room/configuration; pending native joins must drain first.</summary>
    public async Task DisconnectAsync()
    {
        Disconnect();
        var task = _connectionTask;
        if (task != null) await task;
    }

    /// <summary>Call on Unity's main thread before Connect, or after Disconnect has finished.</summary>
    public void Configure(string url, string battleRoom, string token = "", string backendTokenEndpoint = "")
    {
        if (_connectionTask != null && !_connectionTask.IsCompleted)
            throw new InvalidOperationException("Wait for the current publisher session to finish before configuring.");
        serverUrl = url?.Trim() ?? "";
        roomName = battleRoom?.Trim() ?? "";
        accessToken = token?.Trim() ?? "";
        tokenEndpoint = backendTokenEndpoint?.Trim() ?? "";
    }

    /// <summary>Short-lived backend authorization, supplied at runtime; never a LiveKit API secret.</summary>
    public void SetTokenEndpointAuthorization(string authorizationHeader)
    {
        _tokenAuthorization = authorizationHeader ?? "";
    }

    private void ApplyEnvironment()
    {
        serverUrl = Environment.GetEnvironmentVariable("LIVEKIT_URL") ?? serverUrl;
        roomName = Environment.GetEnvironmentVariable("LIVEKIT_ROOM") ?? roomName;
        accessToken = Environment.GetEnvironmentVariable("LIVEKIT_TOKEN") ?? accessToken;
        tokenEndpoint = Environment.GetEnvironmentVariable("LIVEKIT_TOKEN_ENDPOINT") ?? tokenEndpoint;
        publisherIdentity = Environment.GetEnvironmentVariable("LIVEKIT_PUBLISHER_IDENTITY") ?? publisherIdentity;
        _tokenAuthorization = Environment.GetEnvironmentVariable("LIVEKIT_TOKEN_AUTHORIZATION") ?? "";
    }

    private void SetState(PublisherState state)
    {
        if (State == state) return;
        State = state;
        Debug.Log("[LiveKitPublisher] " + state);
        Diagnostic("State", state + " phase=" + _diagnosticStage, false);
        try
        {
            StateChanged?.Invoke(state);
        }
        catch (Exception exception)
        {
            Debug.LogError("[LiveKitPublisher] A StateChanged listener threw an exception.");
            DiagnosticException(exception, "StateChanged.Listener");
        }
    }

    private void ReportError(string error)
    {
        LastError = error;
        Debug.LogWarning("[LiveKitPublisher] " + error);
    }

    private void OnDisable()
    {
        _runtimeMetrics?.Dispose();
        _runtimeMetrics = null;
        DiagnosticLifecycle("OnDisable");
        Disconnect();
    }

    private void OnDestroy()
    {
        _shuttingDown = true;
        DiagnosticLifecycle("OnDestroy");
        Disconnect();
        RestoreFrameSettings();
    }

    private void OnApplicationQuit()
    {
        _shuttingDown = true;
        DiagnosticLifecycle("OnApplicationQuit");
        Disconnect();
    }
}
