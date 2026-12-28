using System;
using System.Collections;
using LiveKit;
using LiveKit.Proto;
using UnityEngine;
using UnityEngine.Rendering;

public sealed partial class LiveKitPublisher
{
    private LocalVideoTrack _videoTrack;
    private LiveKitFrameSource _videoSource;
    private RenderTexture _displayTexture;
    private RenderTexture _outputTexture;
    private Coroutine _captureRoutine;
    private bool _captureFlip;

    private TrackPublishOptions CreatePublishOptions()
    {
        return new TrackPublishOptions
        {
            Source = TrackSource.SourceCamera,
            Stream = "battle-av",
            VideoCodec = codec == PublisherCodec.H264 ? VideoCodec.H264 : VideoCodec.Vp8,
            VideoEncoder = encoderBackend,
            DegradationPreference = DegradationPreference.MaintainFramerateAndResolution,
            Simulcast = enableSimulcast && simulcastNativeReady,
            VideoEncoding = new VideoEncoding
            {
                MaxBitrate = (ulong)bitrateKbps * 1000UL,
                MaxFramerate = framesPerSecond
            }
        };
    }

    private void CreateVideo(Room room)
    {
        if (_videoSource != null || _videoTrack != null)
            throw new InvalidOperationException("A video source already exists; refusing to publish a duplicate.");
        Diagnostic("Video.Allocate", "resolution=" + videoResolution + " camera=" +
            (streamCamera ? streamCamera.name : "(missing)"));
        _outputTexture = CreateTexture(videoResolution.x, videoResolution.y, "LiveKit video output");
        Diagnostic("Video.Source", "renderTextureCreated=" + _outputTexture.IsCreated() +
            " format=" + _outputTexture.graphicsFormat);
        _videoSource = new LiveKitFrameSource(_outputTexture, readbackRingSize);
        _captureFlip = LiveKitCaptureOrientation.ResolveFlip(flipVideoVertically);
        Diagnostic("Capture.Orientation", "platform=" + Application.platform +
            " graphics=" + SystemInfo.graphicsDeviceType + " uvStartsAtTop=" + SystemInfo.graphicsUVStartsAtTop +
            " baselineFlip=" + flipVideoVertically + " effectiveCopyFlip=" + _captureFlip +
            " readbackFlip=True rotation=0 source=" + (streamCamera.targetTexture ? "CameraTarget" : "GameView"));
        _captureSourceEpoch++;
        ResetPerformanceWindow();
        Diagnostic("Video.Conversion", "frameFormat=" + _videoSource.FrameFormat +
            " readbackBytesPerFrame=" + _videoSource.ReadbackBytes + "; GPU-to-CPU transfer remains.");
        Diagnostic("Video.TrackCreate", "Creating LocalVideoTrack from installed TextureVideoSource API.");
        _videoTrack = LocalVideoTrack.CreateVideoTrack("battle-camera", _videoSource, room);
        Debug.Log(streamCamera.targetTexture == null
            ? "[LiveKitPublisher] Capturing final Game View (Main Camera + HUD); camera settings are preserved."
            : "[LiveKitPublisher] Capturing the assigned camera's existing targetTexture.");
    }

    private IEnumerator CaptureFrames()
    {
        var endOfFrame = new WaitForEndOfFrame();
        double nextFrame = 0;
        while (_videoSource != null && !_connectionLost)
        {
            yield return endOfFrame;
            if (_videoSource == null || _connectionLost) yield break;
            double now = Time.realtimeSinceStartupAsDouble;
            bool renderLimited = Application.targetFrameRate > 0 && Application.targetFrameRate <= framesPerSecond;
            if (!renderLimited && now + .0005 < nextFrame) continue;
            double interval = 1.0 / Math.Max(1, framesPerSecond);
            if (nextFrame == 0) nextFrame = now;
            long skipped = Math.Max(0, (long)((now - nextFrame) / interval));
            _scheduleDrops += skipped;
            nextFrame += (skipped + 1) * interval;
            if (_videoSource.Busy) { _busyDrops++; continue; }
            try
            {
                long copyStarted = System.Diagnostics.Stopwatch.GetTimestamp();
                if (!TryValidateCamera(out var error)) throw new InvalidOperationException(error);
                Texture frame = streamCamera.targetTexture;
                if (frame == null)
                {
                    if (Screen.width <= 0 || Screen.height <= 0) continue;
                    if (_displayTexture == null || _displayTexture.width != Screen.width ||
                        _displayTexture.height != Screen.height)
                    {
                        ReleaseTexture(ref _displayTexture);
                        _displayTexture = CreateTexture(Screen.width, Screen.height, "LiveKit display capture");
                    }
                    ScreenCapture.CaptureScreenshotIntoRenderTexture(_displayTexture);
                    frame = _displayTexture;
                }
                CopyWithLetterbox(frame, _outputTexture, _captureFlip);
                double copyMs = (System.Diagnostics.Stopwatch.GetTimestamp() - copyStarted) *
                    1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _captureCopyMilliseconds += copyMs;
                _maxCaptureCopyMilliseconds = Math.Max(_maxCaptureCopyMilliseconds, copyMs);
                if (!_firstCapturedFrameLogged)
                {
                    _firstCapturedFrameLogged = true;
                    Diagnostic("Capture.FirstCopy", "frame=" + frame.width + "x" + frame.height, false);
                }
                _videoSource.Capture();
            }
            catch (Exception exception)
            {
                DiagnosticException(exception, "Capture.Frame");
                ReportError("Video capture failed (" + exception.GetType().Name + ").");
                _connectionLost = true;
            }
        }
    }

    private void LateUpdate()
    {
        if (!_started || _shuttingDown || !_videoPublished || _videoSource == null) return;
        try
        {
            if (!_videoSource.SubmitReady(maxVideoFrameAgeMilliseconds) || _firstSubmittedFrameLogged) return;
            _firstSubmittedFrameLogged = true;
            Diagnostic("Capture.FirstNativeFrame", "Acquired frame submitted after readback; not zero-copy.", false);
        }
        catch (Exception exception)
        {
            DiagnosticException(exception, "Capture.Submit");
            _connectionLost = true;
        }
    }

    private static RenderTexture CreateTexture(int width, int height, string textureName)
    {
        var texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.sRGB)
        {
            name = textureName,
            useMipMap = false,
            autoGenerateMips = false,
            antiAliasing = 1
        };
        if (texture.Create()) return texture;
        DestroyTexture(texture);
        throw new InvalidOperationException("Cannot allocate a video render texture.");
    }

    private static void CopyWithLetterbox(Texture source, RenderTexture destination, bool flipVertically)
    {
        float scale = Mathf.Min((float)destination.width / source.width, (float)destination.height / source.height);
        float width = source.width * scale;
        float height = source.height * scale;
        var previous = RenderTexture.active;
        RenderTexture.active = destination;
        GL.PushMatrix();
        try
        {
            GL.Clear(false, true, Color.black);
            GL.LoadPixelMatrix(0, destination.width, destination.height, 0);
            var rect = new Rect((destination.width - width) / 2, (destination.height - height) / 2, width, height);
            // Apply the resolved backend compensation once here. The bounded ring retains the SDK's
            // existing readback flip; neither native conversion nor per-layer scaling adds a correction.
            var sourceRect = flipVertically ? new Rect(0, 1, 1, -1) : new Rect(0, 0, 1, 1);
            Graphics.DrawTexture(rect, source, sourceRect, 0, 0, 0, 0);
        }
        finally
        {
            GL.PopMatrix();
            RenderTexture.active = previous;
        }
    }

    private void ReleaseVideo()
    {
        Diagnostic("Cleanup.Video", "source=" + (_videoSource != null) + " track=" + (_videoTrack != null));
        var source = _videoSource;
        _videoSource = null;
        try
        {
            if (source != null)
            {
                source.Stop();
                // Pending slots release after their GPU callback, without a main-thread wait.
                source.Dispose();
            }
        }
        catch (Exception exception)
        {
            DiagnosticException(exception, "Cleanup.VideoSource");
            ReportError("Video source cleanup failed (" + exception.GetType().Name + ").");
        }
        finally
        {
            // Track exposes a public FFI SafeHandle, but no public Dispose() in this SDK revision.
            _videoTrack?.Handle?.Dispose();
            _videoTrack = null;
            ReleaseTexture(ref _displayTexture);
            ReleaseTexture(ref _outputTexture);
        }
    }

    private static void ReleaseTexture(ref RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        DestroyTexture(texture);
        texture = null;
    }

    private static void DestroyTexture(RenderTexture texture)
    {
        if (Application.isPlaying) Destroy(texture);
        else DestroyImmediate(texture);
    }
}
