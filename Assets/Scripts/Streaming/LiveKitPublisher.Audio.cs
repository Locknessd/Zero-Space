using System;
using Stopwatch = System.Diagnostics.Stopwatch;
using System.Threading;
using System.Threading.Tasks;
using LiveKit;
using LiveKit.Proto;
using UnityEngine;

public sealed partial class LiveKitPublisher
{
    [Header("Game audio (listener mix, no microphone)")]
    [SerializeField] private bool publishGameAudio = true;
    [SerializeField] private AudioListener streamAudioListener;
    [Range(32, 192)] [SerializeField] private int audioBitrateKbps = 96;
    [Range(20, 100)] [SerializeField] private int maxAudioQueueMilliseconds = 60;
    private LocalAudioTrack _audioTrack;
    private GameMixAudioSource _audioSource;
    private GameAudioTap _audioTap;
    private GameAudioBuffer _audioBuffer;
    private readonly float[] _audioPacket = new float[GameAudioBuffer.PacketFrames * GameAudioBuffer.Channels];
    private bool _audioGrantAllowed;
    private bool _audioPublished;
    private bool _audioNeedsRebind;
    private bool _audioGap;
    private long _audioGapEpisodes;
    private long _audioPackets;
    private double _audioStarted;

    private sealed class GameMixAudioSource : RtcAudioSource
    {
        public override event Action<float[], int, int> AudioRead;
        public GameMixAudioSource(uint queueMs) : base(RtcAudioSourceType.AudioSourceCustom,
            GameAudioBuffer.Rate, GameAudioBuffer.Channels, new AudioProcessingOptions(), queueMs) { }
        public void Push(float[] pcm) => AudioRead?.Invoke(pcm, GameAudioBuffer.Channels, GameAudioBuffer.Rate);
    }

    private async Task PublishGameAudioAsync(Room room, CancellationToken cancellation)
    {
        if (!publishGameAudio) return;
        if (!_audioGrantAllowed)
        {
            Debug.LogWarning("[LiveKitPublisher] Audio skipped: publisher JWT must allow microphone source " +
                "in addition to camera. This source contains game mix, not a physical microphone.");
            return;
        }
        PublishTrackInstruction instruction = null;
        try
        {
            if (_audioSource != null || _audioTrack != null)
                throw new InvalidOperationException("An audio source/track already exists.");
            if (!streamAudioListener) streamAudioListener = FindFirstObjectByType<AudioListener>();
            if (!streamAudioListener || !streamAudioListener.isActiveAndEnabled)
                throw new InvalidOperationException("No active AudioListener for game audio.");
            if (AudioSettings.outputSampleRate <= 0)
                throw new InvalidOperationException("Unity audio output is inactive; configure a Linux audio sink.");
            _audioBuffer = new GameAudioBuffer(100);
            _audioSource = new GameMixAudioSource((uint)maxAudioQueueMilliseconds);
            _audioTrack = LocalAudioTrack.CreateAudioTrack("battle-audio", _audioSource, room);
            Diagnostic("Audio.Publish", "48 kHz stereo, 10 ms PCM, processing disabled, queueMs=" +
                maxAudioQueueMilliseconds + " bitrateKbps=" + audioBitrateKbps);
            instruction = room.LocalParticipant.PublishTrack(_audioTrack, new TrackPublishOptions
            {
                Source = TrackSource.SourceMicrophone,
                Stream = "battle-av",
                AudioEncoding = new AudioEncoding { MaxBitrate = (ulong)audioBitrateKbps * 1000 },
                Dtx = false,
                Red = true
            });
            await WaitForOperationAsync(instruction, "Audio.PublishTrack", cancellation);
            if (instruction.IsError || string.IsNullOrEmpty(_audioTrack.Sid) ||
                !room.LocalParticipant.Tracks.ContainsKey(_audioTrack.Sid))
                throw new InvalidOperationException("Audio publication failed or has no registered SID.");
            _audioSource.Start();
            AttachAudioTap();
            _audioPublished = true;
            _audioStarted = Time.realtimeSinceStartupAsDouble;
            AudioSettings.OnAudioConfigurationChanged += OnGameAudioConfigurationChanged;
            Diagnostic("Audio.Published", "name=battle-audio sid=" + _audioTrack.Sid +
                " listener=" + streamAudioListener.name + " inputRate=" + AudioSettings.outputSampleRate +
                " speakerMode=" + AudioSettings.speakerMode + " volume=" + AudioListener.volume);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            DiagnosticException(exception, "Audio.Publish");
            if (instruction != null && !instruction.IsDone)
            {
                room.Disconnect();
                await instruction;
            }
            ReleaseAudio();
            Debug.LogWarning("[LiveKitPublisher] Game audio unavailable; video session remains active.");
        }
        finally
        {
            if (instruction != null && !instruction.IsDone)
            {
                room.Disconnect();
                await instruction;
            }
        }
    }

    private void AttachAudioTap()
    {
        DetachAudioTap();
        if (!streamAudioListener) streamAudioListener = FindFirstObjectByType<AudioListener>();
        if (!streamAudioListener || !streamAudioListener.isActiveAndEnabled)
            throw new InvalidOperationException("AudioListener was destroyed or disabled.");
        _audioTap = streamAudioListener.gameObject.AddComponent<GameAudioTap>();
        _audioTap.Bind(_audioBuffer);
        _audioNeedsRebind = false;
    }

    private void OnGameAudioConfigurationChanged(bool deviceChanged) => _audioNeedsRebind = true;

    private void PumpGameAudio()
    {
        if (!_audioPublished || _audioSource == null || _audioBuffer == null) return;
        try
        {
            if (_audioNeedsRebind || !_audioTap) AttachAudioTap();
            // At 30 render FPS, normally 3-4 packets are ready. Never drain an unbounded backlog.
            for (int count = 0; count < 6 && _audioBuffer.TryReadPacket(_audioPacket,
                maxAudioQueueMilliseconds); count++)
            {
                _audioSource.Push(_audioPacket);
                _audioPackets++;
            }
            long last = _audioBuffer.LastCallbackTicks;
            bool gap = Time.realtimeSinceStartupAsDouble - _audioStarted > 2 &&
                (last == 0 || (Stopwatch.GetTimestamp() - last) / (double)Stopwatch.Frequency > .2);
            if (gap && !_audioGap) _audioGapEpisodes++;
            _audioGap = gap;
        }
        catch (Exception exception)
        {
            DiagnosticException(exception, "Audio.Pump");
            ReleaseAudio();
        }
    }

    private void DetachAudioTap()
    {
        if (!_audioTap) return;
        _audioTap.Bind(null);
        _audioTap.enabled = false;
        if (Application.isPlaying) Destroy(_audioTap);
        else DestroyImmediate(_audioTap);
        _audioTap = null;
    }

    private void StopGameAudio()
    {
        _audioPublished = false;
        AudioSettings.OnAudioConfigurationChanged -= OnGameAudioConfigurationChanged;
        DetachAudioTap();
        _audioSource?.Stop();
    }

    private void ReleaseAudio()
    {
        StopGameAudio();
        var source = _audioSource;
        _audioSource = null;
        try { source?.Dispose(); }
        finally
        {
            _audioTrack?.Handle?.Dispose();
            _audioTrack = null;
            _audioBuffer = null;
        }
    }
}
