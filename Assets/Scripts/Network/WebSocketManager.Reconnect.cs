using System;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public partial class WebSocketManager
{
    private CancellationTokenSource _bomReconnectLifetime;
    private Task _bomReconnectTask;

    private void StartBomReconnectLoop()
    {
        if (_bomReconnectTask != null && !_bomReconnectTask.IsCompleted) return;
        _isClosing = false;
        _bomReconnectLifetime = new CancellationTokenSource();
        _bomReconnectTask = RunBomReconnectLoop(_bomReconnectLifetime);
    }

    private async Task RunBomReconnectLoop(CancellationTokenSource lifetime)
    {
        var cancel = lifetime.Token;
        int failures = 0;
        try
        {
            await Task.Yield();
            while (!cancel.IsCancellationRequested && !_destroyed && !_isClosing && !_bomAuthFailed)
            {
                double connectedAt = 0;
                try
                {
                    await ConnectAsync();
                    if (IsConnected()) connectedAt = Time.realtimeSinceStartupAsDouble;
                    while (IsConnected() && !cancel.IsCancellationRequested && !_bomAuthFailed)
                        await Task.Delay(200, cancel);
                }
                catch (OperationCanceledException) when (cancel.IsCancellationRequested) { break; }
                catch (Exception exception)
                {
                    Debug.LogWarning("[BOM Socket] Interrupted: " + RedactBomSocketError(exception.Message));
                }
                if (cancel.IsCancellationRequested || _destroyed || _isClosing) break;
                await RetireBomSocket();
                if (_bomAuthFailed)
                {
                    Debug.LogError("[BOM Socket] Authentication rejected; fix credential and restart.");
                    break;
                }
                if (!_autoReconnect) break;
                if (connectedAt > 0 && Time.realtimeSinceStartupAsDouble - connectedAt >= 10) failures = 0;
                double delay = BomRetryDelay(++failures);
                Debug.Log("[BOM Socket] Reconnecting attempt=" + failures + " delaySeconds=" + delay);
                await Task.Delay(TimeSpan.FromSeconds(delay), cancel);
            }
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        finally
        {
            if (_bomReconnectLifetime == lifetime) _bomReconnectLifetime = null;
            lifetime.Dispose();
        }
    }

    private async Task RetireBomSocket()
    {
        var socket = _ws;
        _ws = null;
        _bomSubscribedSocket = null;
        System.Threading.Interlocked.Exchange(ref _bomConnectionReset, 1);
        _bomSignals.Clear();
        if (socket == null) return;
        await CloseBomSocketAsync(() => socket.DisconnectAsync(), () => socket.Dispose());
    }

    private static async Task CloseBomSocketAsync(Func<Task> disconnect, Action dispose)
    {
        try
        {
            var closing = disconnect();
            if (await Task.WhenAny(closing, Task.Delay(2000)) == closing) await closing;
            else
            {
                Debug.LogWarning("[BOM Socket] Close handshake timed out; aborting the old transport.");
                _ = closing.ContinueWith(task => { var observed = task.Exception; },
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);
            }
        }
        catch (Exception) { /* Already closed; retain the match and replay cursor. */ }
        finally { dispose(); }
    }

    internal static double BomRetryDelay(int failure) =>
        failure <= 1 ? 1 : failure == 2 ? 2 : failure == 3 ? 5 : failure == 4 ? 10 : 15;

    private string RedactBomSocketError(string message)
    {
        string safe = message ?? "Connection failed";
        if (!string.IsNullOrEmpty(_serviceToken)) safe = safe.Replace(_serviceToken, "[REDACTED]");
        safe = Regex.Replace(safe, @"\bBearer\s+[^\s,;]+", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
        return Regex.Replace(safe, @"\beyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+", "[JWT REDACTED]");
    }
}
