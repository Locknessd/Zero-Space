using System;
using System.Threading;
using System.Threading.Tasks;
using LiveKit;
using LiveKit.Proto;
using UnityEngine;
using SdkInstruction = LiveKit.Internal.Threading.YieldInstruction;

public sealed partial class LiveKitPublisher
{
    private async Task RunConnectionLoopAsync(CancellationTokenSource lifetime)
    {
        var cancellation = lifetime.Token;
        int failures = 0;
        try
        {
            // Ensure Connect has stored the task before any synchronous failure can finish the loop.
            await Task.Yield();
            while (!cancellation.IsCancellationRequested)
            {
                double publishingStarted = 0;
                bool permanentFailure = false;
                double serverRetryAfter = 0;
                try
                {
                    LastError = "";
                    BeginDiagnosticAttempt();
                    SetState(PublisherState.Connecting);
                    var credentials = await GetCredentialsAsync(cancellation);
                    cancellation.ThrowIfCancellationRequested();
                    await RunSessionAsync(credentials, cancellation, () =>
                        publishingStarted = Time.realtimeSinceStartupAsDouble);
                }
                catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
                {
                    Diagnostic("Canceled", "Owner canceled during phase=" + _diagnosticStage, false);
                    break;
                }
                catch (Exception exception)
                {
                    DiagnosticException(exception, _diagnosticStage);
                    if (exception is TokenEndpointFailure tokenFailure)
                    {
                        permanentFailure = tokenFailure.Permanent;
                        serverRetryAfter = tokenFailure.RetryAfter;
                    }
                    if (exception is EncoderRequirementFailure || _encoderRequirementFailure != null)
                        permanentFailure = true;
                    // Our errors contain no token, endpoint response body, or authorization header.
                    string message = exception is InvalidOperationException || exception is TimeoutException
                        ? exception.Message : "Publisher operation failed (" + exception.GetType().Name + ").";
                    ReportError(message);
                }
                finally
                {
                    ReleaseSession();
                }
                if (cancellation.IsCancellationRequested) break;
                SetState(PublisherState.Disconnected);
                if (publishingStarted > 0 && Time.realtimeSinceStartupAsDouble - publishingStarted >= 10)
                    failures = 0;
                failures++;
                if (permanentFailure || !autoReconnect ||
                    (maxReconnectAttempts > 0 && failures > maxReconnectAttempts)) break;
                SetState(PublisherState.Reconnecting);
                double delay = Math.Max(ReconnectDelay(failures), serverRetryAfter);
                Debug.Log($"[LiveKitPublisher] Retry {failures} in {delay:0.0}s.");
                await DelayAsync(delay, cancellation);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Explicit stop, disable, destroy, or application quit.
        }
        finally
        {
            ReleaseSession();
            SetState(PublisherState.Disconnected);
            if (_activePublisher == this) _activePublisher = null;
            if (_lifetime == lifetime) _lifetime = null;
            lifetime.Dispose();
            // Re-enable/Connect while a canceled native operation was draining requests a fresh session.
            if (_wantConnection && cancellation.IsCancellationRequested && !_shuttingDown && this != null)
            {
                await Task.Yield();
                _connectionTask = null;
                Connect();
            }
        }
    }

    private async Task RunSessionAsync(Credentials credentials, CancellationToken cancellation, Action onPublished)
    {
        PrepareEncoderBackend();
        Diagnostic("Room.Create", "Creating SDK Room.");
        var room = new Room();
        _room = room;
        _connectionLost = false;
        _sdkReconnecting = false;
        _encoderRequirementFailure = null;
        _encoderEvidenceStarted = 0;
        _softwareEncoderFallbackLogged = false;
        room.ConnectionStateChanged += OnConnectionStateChanged;
        room.DisconnectedWithReason += OnRoomDisconnected;
        ConnectInstruction connect = null;
        PublishTrackInstruction publish = null;
        try
        {
            Diagnostic("Room.Connect", "url=" + SafeEndpoint(credentials.Url) + " autoSubscribe=false.");
            connect = room.Connect(credentials.Url, credentials.Token, new LiveKit.RoomOptions
            {
                AutoSubscribe = false,
                Dynacast = false,
                AdaptiveStream = false,
                JoinRetries = 0
            });
            await WaitForOperationAsync(connect, "Connect", cancellation);
            Diagnostic("Room.ConnectResult", "isError=" + connect.IsError + " state=" + room.ConnectionState +
                " localParticipant=" + (room.LocalParticipant != null));
            if (connect.IsError || room.ConnectionState != ConnectionState.ConnConnected ||
                room.LocalParticipant == null)
                throw new InvalidOperationException("LiveKit Connect failed; check URL, token, TLS and server logs.");
            if (!string.Equals(room.Name, roomName, StringComparison.Ordinal))
                throw new InvalidOperationException("Connected room differs from the configured Room Name.");
            SetState(PublisherState.Connected);
            cancellation.ThrowIfCancellationRequested();
            CreateVideo(room);
            Diagnostic("Track.Publish", "name=battle-camera codec=" + codec + " bitrateKbps=" + bitrateKbps);
            publish = room.LocalParticipant.PublishTrack(_videoTrack, CreatePublishOptions());
            await WaitForOperationAsync(publish, "PublishTrack", cancellation);
            Diagnostic("Track.PublishResult", "isError=" + publish.IsError + " sid=" + _videoTrack?.Sid);
            // Check publication registration as well as the SDK operation status.
            if (publish.IsError || _connectionLost || string.IsNullOrEmpty(_videoTrack?.Sid) ||
                !room.LocalParticipant.Tracks.ContainsKey(_videoTrack.Sid))
                throw new InvalidOperationException("PublishTrack failed or returned no registered video publication.");
            _videoPublished = true;
            _videoSource.Start();
            ResetPerformanceWindow();
            ResetWebRtcStatistics();
            Diagnostic("Capture.Start", "Starting source and end-of-frame capture.");
            _captureRoutine = StartCoroutine(CaptureFrames());
            SetState(PublisherState.Publishing);
            Debug.Log($"[LiveKitPublisher] Video published: {room.Name}, {_videoTrack.Sid}, " +
                $"{videoResolution.x}x{videoResolution.y}, <= {framesPerSecond} FPS, <= {bitrateKbps} kbps, {codec}.");
            await PublishGameAudioAsync(room, cancellation);
            onPublished();
            while (!_connectionLost)
            {
                cancellation.ThrowIfCancellationRequested();
                if (_sdkReconnecting &&
                    Time.realtimeSinceStartupAsDouble - _sdkReconnectStarted > sdkReconnectTimeoutSeconds)
                    throw new TimeoutException("SDK reconnect timed out; closing the old room before retrying.");
                if (!TryValidateCamera(out var cameraError))
                    throw new InvalidOperationException(cameraError);
                await Task.Yield();
            }
            if (_encoderRequirementFailure != null) throw new EncoderRequirementFailure(_encoderRequirementFailure);
            throw new InvalidOperationException(string.IsNullOrEmpty(LastError) ? "LiveKit disconnected." : LastError);
        }
        finally
        {
            room.ConnectionStateChanged -= OnConnectionStateChanged;
            room.DisconnectedWithReason -= OnRoomDisconnected;
            // This SDK cannot cancel Connect. Keep the single-session gate until the native callback
            // completes, then close even a late successful join. Never let it evict a newer publisher.
            if (connect != null && !connect.IsDone)
            {
                Diagnostic("Cleanup.PendingConnect", "Waiting for native Connect before disposing this room.");
                Debug.LogWarning("[LiveKitPublisher] Waiting for pending native Connect before another join.");
                await connect;
            }
            if (publish != null && !publish.IsDone)
            {
                Diagnostic("Cleanup.PendingPublish", "Disconnecting and draining publication.");
                room.Disconnect();
                await publish;
            }
            Diagnostic("Cleanup.SessionRoom", "Disposing SDK room.");
            room.Dispose();
        }
    }

    private void OnConnectionStateChanged(ConnectionState state)
    {
        Diagnostic("Room.State", state.ToString(), false);
        if (state == ConnectionState.ConnReconnecting)
        {
            if (!_sdkReconnecting) _sdkReconnectStarted = Time.realtimeSinceStartupAsDouble;
            _sdkReconnecting = true;
            SetState(PublisherState.Reconnecting);
            if (!autoReconnect) _connectionLost = true;
        }
        else if (state == ConnectionState.ConnConnected && _sdkReconnecting)
        {
            _sdkReconnecting = false;
            SetState(_videoPublished ? PublisherState.Publishing : PublisherState.Connected);
        }
        else if (state == ConnectionState.ConnDisconnected)
        {
            _connectionLost = true;
            SetState(PublisherState.Disconnected);
        }
    }

    private void OnRoomDisconnected(Room room, DisconnectReason reason)
    {
        Diagnostic("Room.Disconnected", "reason=" + reason, false);
        _connectionLost = true;
        ReportError("Disconnected: " + reason);
        SetState(PublisherState.Disconnected);
    }

    private async Task WaitForOperationAsync(SdkInstruction instruction, string operation,
        CancellationToken cancellation)
    {
        Diagnostic(operation + ".Await", "timeoutSeconds=" + operationTimeoutSeconds);
        double deadline = Time.realtimeSinceStartupAsDouble + operationTimeoutSeconds;
        while (!instruction.IsDone)
        {
            cancellation.ThrowIfCancellationRequested();
            if (_connectionLost) throw new InvalidOperationException(operation + " interrupted by disconnect.");
            if (Time.realtimeSinceStartupAsDouble > deadline)
            {
                ReportError(operation + " timed out; draining the SDK operation before any new session.");
                SetState(PublisherState.Disconnected);
                throw new TimeoutException(operation + " timed out.");
            }
            await Task.Yield();
        }
        // Resume on the next Unity tick before creating or cleaning up capture resources.
        await Task.Yield();
        cancellation.ThrowIfCancellationRequested();
        Diagnostic(operation + ".Complete", "isDone=" + instruction.IsDone + " isError=" + instruction.IsError);
    }

    private double ReconnectDelay(int failureCount)
    {
        return Math.Min(Math.Max(1, maxReconnectDelaySeconds),
            WebSocketManager.BomRetryDelay(failureCount) * Math.Max(.1, initialReconnectDelaySeconds));
    }

    private static async Task DelayAsync(double seconds, CancellationToken cancellation)
    {
        double deadline = Time.realtimeSinceStartupAsDouble + seconds;
        while (Time.realtimeSinceStartupAsDouble < deadline)
        {
            cancellation.ThrowIfCancellationRequested();
            await Task.Yield();
        }
    }

    private void ReleaseSession()
    {
        Diagnostic("Cleanup.Session", "room=" + (_room != null) + " captureRoutine=" + (_captureRoutine != null));
        _videoPublished = false;
        StopGameAudio();
        ResetWebRtcStatistics();
        if (_captureRoutine != null)
        {
            Diagnostic("Cleanup.StopCapture", "Stopping capture coroutine.");
            StopCoroutine(_captureRoutine);
            _captureRoutine = null;
        }
        if (_room != null)
        {
            var room = _room;
            _room = null;
            room.ConnectionStateChanged -= OnConnectionStateChanged;
            room.DisconnectedWithReason -= OnRoomDisconnected;
            try
            {
                // Disconnect unpublishes the room's tracks; no concurrent Unpublish request is needed.
                room.Dispose();
            }
            catch (Exception exception)
            {
                DiagnosticException(exception, "Cleanup.Room");
                ReportError("Room cleanup failed (" + exception.GetType().Name + ").");
            }
        }
        ReleaseAudio();
        ReleaseVideo();
    }
}
