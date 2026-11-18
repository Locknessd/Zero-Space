using System;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;

public sealed partial class LiveKitPublisher
{
    private sealed class TokenEndpointFailure : InvalidOperationException
    {
        public readonly bool Permanent;
        public readonly double RetryAfter;

        public TokenEndpointFailure(long status, double retryAfter, string code)
            : base("Backend token request failed (HTTP " + status + ", code=" + code + ").")
        {
            Permanent = status == 400 || status == 401 || status == 403 || status == 404;
            RetryAfter = retryAfter;
        }
    }

    private sealed class Credentials
    {
        public string Url;
        public string Token;
    }

    private bool TryValidateConfiguration(out string error)
    {
        error = "";
        if (enableSimulcast && !simulcastNativeReady)
        {
            error = "Custom simulcast requires the BOM native FFI extension. Build/install it using " +
                "Tools/BomRenderer/Native/build-linux-ffi.sh, or explicitly disable LIVEKIT_VIDEO_SIMULCAST.";
            return false;
        }
#if !UNITY_EDITOR_WIN && !UNITY_EDITOR_LINUX && !UNITY_STANDALONE_WIN && !UNITY_STANDALONE_LINUX
        error = "This publisher supports Windows/Linux Standalone and their Editors only.";
        return false;
#endif
        if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null || !SystemInfo.supportsAsyncGPUReadback)
            error = "Video publishing requires a graphics device with AsyncGPUReadback; do not use -nographics.";
        else if (requireHardwareRendering && IsSoftwareGraphics(SystemInfo.graphicsDeviceName,
            SystemInfo.graphicsDeviceVendor))
            error = "Software rendering detected. Fix NVIDIA/X11/VirtualGL on the host; Unity cannot select its driver.";
        else if (requireHardwareEncoding && encoderBackend == LiveKit.Proto.VideoEncoderBackend.EncoderBackendSoftware)
            error = "Software encoder conflicts with LIVEKIT_REQUIRE_HARDWARE=1. Select NVENC/AUTO or explicitly use 0.";
        else if (encoderBackend == LiveKit.Proto.VideoEncoderBackend.EncoderBackendNvenc && codec != PublisherCodec.H264)
            error = "NVENC requires H264 in this publisher. Set LIVEKIT_VIDEO_CODEC=H264 or select H264 in Inspector.";
        else if (readbackRingSize < 2 || readbackRingSize > 8)
            error = "Readback ring capacity must be between 2 and 8.";
        else if (string.IsNullOrWhiteSpace(roomName))
            error = "Fill Room Name before connecting (the JWT must grant that same room).";
        else if (videoResolution.x < 2 || videoResolution.y < 2 ||
            videoResolution.x > SystemInfo.maxTextureSize || videoResolution.y > SystemInfo.maxTextureSize ||
            videoResolution.x % 2 != 0 || videoResolution.y % 2 != 0)
            error = "Video resolution must have even dimensions within the GPU texture limit.";
        else if (framesPerSecond < 1 || framesPerSecond > 60 || bitrateKbps < 100)
            error = "Use 1-60 FPS and a bitrate of at least 100 kbps.";
        else if (operationTimeoutSeconds < 1 || sdkReconnectTimeoutSeconds < 1 || maxReconnectAttempts < 0)
            error = "Connection timeouts must be positive and retry count cannot be negative.";
        else if (!string.IsNullOrWhiteSpace(tokenEndpoint))
        {
            if (!IsUrl(tokenEndpoint, "https", "http")) error = "Backend Token Endpoint must be an HTTP(S) URL.";
            else if (!string.IsNullOrWhiteSpace(serverUrl) && !IsUrl(serverUrl, "wss", "ws"))
                error = "LiveKit Server URL must be a WS(S) URL.";
        }
        else if (!IsUrl(serverUrl, "wss", "ws") || string.IsNullOrWhiteSpace(accessToken))
            error = "Fill LiveKit Server URL and Access Token, or configure a Backend Token Endpoint.";
        if (error.Length > 0) return false;
        return TryValidateCamera(out error);
    }

    private bool TryValidateCamera(out string error)
    {
        error = "";
        if (streamCamera == null) streamCamera = Camera.main;
        if (streamCamera == null || !streamCamera.isActiveAndEnabled)
            error = "Assign an active stream Camera or an active MainCamera.";
        else if (streamCamera.targetTexture == null &&
            (streamCamera != Camera.main || streamCamera.targetDisplay != 0 ||
                streamCamera.rect != new Rect(0, 0, 1, 1)))
            error = "Display capture needs the full-viewport Main Camera on display 0. " +
                "For another camera, supply its existing targetTexture.";
        return error.Length == 0;
    }

    private static bool IsUrl(string value, string firstScheme, string secondScheme)
    {
        return Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) &&
            !string.IsNullOrEmpty(uri.Host) && (uri.Scheme == firstScheme || uri.Scheme == secondScheme);
    }

    private async Task<Credentials> GetCredentialsAsync(CancellationToken cancellation)
    {
        var credentials = new Credentials { Url = (serverUrl ?? "").Trim(), Token = (accessToken ?? "").Trim() };
        if (!string.IsNullOrWhiteSpace(tokenEndpoint))
        {
            var payload = new JObject
            {
                ["room_name"] = roomName,
                ["participant_identity"] = string.IsNullOrWhiteSpace(publisherIdentity)
                    ? "unity-" + roomName : publisherIdentity
            };
            using var request = new UnityWebRequest(tokenEndpoint.Trim(), UnityWebRequest.kHttpVerbPOST);
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(payload.ToString()));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.timeout = Mathf.CeilToInt(operationTimeoutSeconds);
            request.SetRequestHeader("Content-Type", "application/json");
            if (!string.IsNullOrWhiteSpace(_tokenAuthorization))
                request.SetRequestHeader("Authorization", _tokenAuthorization);
            Diagnostic("Token.Request", "POST " + SafeEndpoint(tokenEndpoint) + " room=" + roomName +
                " identity=" + payload.Value<string>("participant_identity"));
            var operation = request.SendWebRequest();
            while (!operation.isDone)
            {
                if (cancellation.IsCancellationRequested)
                {
                    Diagnostic("Token.Abort", "Lifetime cancellation requested.");
                    request.Abort();
                    cancellation.ThrowIfCancellationRequested();
                }
                await Task.Yield();
            }
            cancellation.ThrowIfCancellationRequested();
            Diagnostic("Token.Response", "HTTP=" + request.responseCode + " result=" + request.result +
                " transport=" + request.error);
            if (request.result != UnityWebRequest.Result.Success)
            {
                double retryAfter = 0;
                if (request.responseCode == 429)
                    double.TryParse(request.GetResponseHeader("retry-after"),
                        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
                        out retryAfter);
                string code = BackendErrorCode(request.downloadHandler.text);
                throw new TokenEndpointFailure(request.responseCode, Math.Max(0, Math.Min(180, retryAfter)), code);
            }
            try
            {
                var response = JObject.Parse(request.downloadHandler.text);
                credentials.Token = (string)(response["participant_token"] ?? response["token"]);
                if (string.IsNullOrWhiteSpace(credentials.Url))
                    credentials.Url = (string)response["server_url"];
            }
            catch (Exception)
            {
                throw new InvalidOperationException("Backend token response must be a JSON object with participant_token.");
            }
        }
        if (!IsUrl(credentials.Url, "wss", "ws"))
            throw new InvalidOperationException("Missing or invalid LiveKit WS(S) URL in Inspector/backend response.");
        ValidateTokenRoom(credentials.Token);
        Diagnostic("Token.Validated", "room grant and expiry accepted; url=" + SafeEndpoint(credentials.Url) +
            "; signature/permissions remain validated by LiveKit server.");
        return credentials;
    }

    private void ValidateTokenRoom(string token)
    {
        JObject claims;
        try
        {
            string[] parts = token.Split('.');
            if (parts.Length != 3) throw new FormatException();
            string payload = parts[1].Replace('-', '+').Replace('_', '/');
            payload = payload.PadRight((payload.Length + 3) / 4 * 4, '=');
            claims = JObject.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(payload)));
        }
        catch (Exception)
        {
            throw new InvalidOperationException("Missing or malformed LiveKit JWT. Fetch a publisher token from backend.");
        }
        // This is a configuration check only. LiveKit Server verifies the JWT signature and permissions.
        var grant = claims["video"] as JObject;
        if ((string)grant?["room"] != roomName || (bool?)grant?["roomJoin"] != true)
            throw new InvalidOperationException("JWT roomJoin/room grant does not match Room Name.");
        if ((bool?)grant["canPublish"] == false)
            throw new InvalidOperationException("This token disallows publishing; use a publisher token.");
        var sources = grant["canPublishSources"] as JArray;
        _audioGrantAllowed = sources == null || sources.Any(value =>
            value.Type == JTokenType.String && (string)value == "microphone");
        if (sources != null && !sources.Any(value => value.Type == JTokenType.String && (string)value == "camera"))
            throw new InvalidOperationException("Publisher JWT must permit the camera track source.");
        if ((long?)claims["exp"] is long expiry && expiry <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            throw new InvalidOperationException("LiveKit JWT expired. Refresh it through the backend token endpoint.");
    }
}
