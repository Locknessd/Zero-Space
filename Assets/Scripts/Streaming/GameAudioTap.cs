using System.Threading;
using UnityEngine;

/// <summary>Attach to the active AudioListener to observe the full game mix. Never edits Unity's audio.</summary>
public sealed class GameAudioTap : MonoBehaviour
{
    private GameAudioBuffer buffer;
    private int sampleRate;
    public void Bind(GameAudioBuffer target) => Volatile.Write(ref buffer, target);

    private void OnEnable()
    {
        RefreshFormat(false);
        AudioSettings.OnAudioConfigurationChanged += RefreshFormat;
    }

    private void OnDisable()
    {
        AudioSettings.OnAudioConfigurationChanged -= RefreshFormat;
        Bind(null);
    }

    private void RefreshFormat(bool deviceChanged) => Volatile.Write(ref sampleRate, AudioSettings.outputSampleRate);

    private void OnAudioFilterRead(float[] data, int channels)
    {
        // DSP thread: no Unity API, FFI, logging, allocation or locks here.
        var target = Volatile.Read(ref buffer);
        if (target != null) target.Write(data, channels, Volatile.Read(ref sampleRate));
    }
}
