using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    [Header("Diagnostics")]
    [SerializeField] private bool detailedDiagnostics = true;
    [SerializeField] private bool fullExceptionStacks = true;
    private bool _diagnosticsInitialized;
    private int _diagnosticOwner;
    private int _diagnosticAttempt;
    private string _diagnosticStage = "Startup";
    private string _diagnosticObject = "not-started";
    private string _diagnosticScene = "unknown";
    private bool _firstCapturedFrameLogged;
    private bool _firstSubmittedFrameLogged;

    private void InitializeDiagnostics()
    {
        if (_diagnosticsInitialized) return;
        _diagnosticsInitialized = true;
        _diagnosticOwner = GetInstanceID();
        _diagnosticObject = gameObject.name;
        _diagnosticScene = gameObject.scene.name;
        if (fullExceptionStacks) Application.SetStackTraceLogType(LogType.Exception, StackTraceLogType.Full);
        bool quitArgument = Array.Exists(Environment.GetCommandLineArgs(), arg => arg == "-quit");
        Diagnostic("Startup", "object=" + _diagnosticObject + " scene=" + _diagnosticScene +
            " Unity=" + Application.unityVersion + " batchMode=" + Application.isBatchMode +
            " quitArgument=" + quitArgument + " graphics=" + SystemInfo.graphicsDeviceType +
            " GPU=" + SystemInfo.graphicsDeviceName + " asyncReadback=" + SystemInfo.supportsAsyncGPUReadback);
    }

    private void BeginDiagnosticAttempt()
    {
        _diagnosticAttempt++;
        _firstCapturedFrameLogged = _firstSubmittedFrameLogged = false;
        Diagnostic("Attempt", "room=" + roomName + " tokenEndpoint=" + SafeEndpoint(tokenEndpoint) +
            " hasAuthorization=" + !string.IsNullOrWhiteSpace(_tokenAuthorization));
    }

    private string DiagnosticPrefix(string step) => "[LiveKitPublisher][owner=" + _diagnosticOwner +
        " attempt=" + _diagnosticAttempt + " step=" + step + "] ";

    private void Diagnostic(string step, string message, bool changeStage = true)
    {
        if (changeStage) _diagnosticStage = step;
        if (detailedDiagnostics) Debug.Log(DiagnosticPrefix(step) + SanitizeDiagnostic(message));
    }

    private void DiagnosticException(Exception exception, string step)
    {
        Debug.LogError(DiagnosticPrefix(step) + SanitizeDiagnostic(exception.ToString()));
    }

    private void DiagnosticLifecycle(string reason)
    {
        Diagnostic("Lifecycle", reason + " object=" + _diagnosticObject + " scene=" + _diagnosticScene +
            " shuttingDown=" + _shuttingDown + " ownerAlive=" + (this != null), false);
    }

    private async void ObserveConnectionTask(Task task)
    {
        try { await task; }
        catch (OperationCanceledException) { Diagnostic("TaskCanceled", "Connection task canceled.", false); }
        catch (Exception exception) { DiagnosticException(exception, "TaskFault/" + _diagnosticStage); }
    }

    private string SanitizeDiagnostic(string message) => RedactDiagnostic(message,
        accessToken, _tokenAuthorization, BomRendererSettings.RendererToken);

    private static string RedactDiagnostic(string text, params string[] secrets)
    {
        if (string.IsNullOrEmpty(text)) return "";
        foreach (string secret in secrets)
            if (!string.IsNullOrEmpty(secret)) text = text.Replace(secret, "[REDACTED]");
        text = Regex.Replace(text, @"\bBearer\s+[^\s,;]+", "Bearer [REDACTED]", RegexOptions.IgnoreCase);
        return Regex.Replace(text, @"\beyJ[A-Za-z0-9_-]*\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+", "[JWT REDACTED]");
    }

    private static string SafeEndpoint(string endpoint)
    {
        if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri)) return "(unset/invalid)";
        return uri.Scheme + "://" + uri.DnsSafeHost + (uri.IsDefaultPort ? "" : ":" + uri.Port) + uri.AbsolutePath;
    }

    private static string BackendErrorCode(string body)
    {
        try
        {
            var json = Newtonsoft.Json.Linq.JObject.Parse(body);
            string code = (string)(json["error"]?["code"] ?? json["code"]);
            return code != null && Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{1,80}\z") ? code : "(unspecified)";
        }
        catch (Exception) { return "(unavailable)"; }
    }
}
