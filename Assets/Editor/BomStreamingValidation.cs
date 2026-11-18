using System;
using System.IO;
using System.Linq;
using System.Reflection;
using LiveKit;
using LiveKit.Proto;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Offline native handles, bounded PCM and configuration checks. Never joins a server room.</summary>
[InitializeOnLoad]
public static class BomStreamingValidation
{
    private const string Request = "Temp/BomStreamingValidation.request";
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private static int checks;
    static BomStreamingValidation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        string command = File.ReadAllText(Request);
        File.Delete(Request);
        if (command.StartsWith("build-linux|", StringComparison.Ordinal)) BuildLinux(command.Substring(12));
        else Validate();
    }

    private static void BuildLinux(string output)
    {
        var report = new JObject { ["output"] = output, ["utc"] = DateTime.UtcNow.ToString("O") };
        try
        {
            typeof(BomRendererBuild).GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { BuildTarget.StandaloneLinux64, output, BuildOptions.None });
            report["status"] = "PASS";
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = (exception.InnerException ?? exception).ToString();
        }
        Directory.CreateDirectory("Temp/BomStreamingUpgrade");
        File.WriteAllText("Temp/BomStreamingUpgrade/linux-build.json", report.ToString());
        Debug.Log("[BOM Streaming Build] " + report);
    }

    [MenuItem("Tools/Streaming/BOM/Validate GPU and Game Audio (Offline)")]
    public static void Validate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        checks = 0;
        var report = new JObject
        {
            ["utc"] = DateTime.UtcNow.ToString("O"), ["graphicsName"] = SystemInfo.graphicsDeviceName,
            ["graphicsVendor"] = SystemInfo.graphicsDeviceVendor,
            ["graphicsAPI"] = SystemInfo.graphicsDeviceType.ToString(),
            ["scope"] = "Editor offline only; no room join, publish acknowledgement, VPS FPS or sound playback claim"
        };
        try
        {
            ValidatePcm();
            ValidateLabels();
            ValidateGraphicsDetection();
            ValidateNativeAudioHandles();
            LiveKitPublisherValidation.Run();
            Check(File.ReadAllText("Temp/LiveKitPublisherValidation.txt").Contains("PASS: all offline checks"),
                "Existing token, camera, video and cleanup checks failed.");
            LiveKitPublisherOrientationValidation.Run();
            Check(File.ReadAllText("Temp/LiveKitPublisherOrientation.txt").Contains("PASS:"),
                "GPU orientation check failed.");
            report["status"] = "PASS";
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        report["checks"] = checks;
        Directory.CreateDirectory("Temp/BomStreamingUpgrade");
        File.WriteAllText("Temp/BomStreamingUpgrade/editor-validation.json", report.ToString());
        Debug.Log("[BOM Streaming Validation] " + report);
    }

    private static void Check(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void ValidatePcm()
    {
        var pcm = Enumerable.Repeat(.25f, 480).ToArray();
        var packet = new float[960];
        var buffer = new GameAudioBuffer();
        buffer.Write(pcm, 1, 48000);
        Check(buffer.TryReadPacket(packet, 60), "No 48 kHz packet.");
        Check(packet.All(value => value == .25f), "Mono was not copied to stereo.");
        Check(!buffer.TryReadPacket(packet, 60), "Old audio repeated after draining.");
        buffer = new GameAudioBuffer();
        var input = Enumerable.Repeat(.125f, 441).ToArray();
        for (int i = 0; i < 100; i++)
        {
            buffer.Write(input, 1, 44100);
            while (buffer.TryReadPacket(packet, 60))
                Check(packet.All(value => value == .125f), "44.1 kHz resampling corrupted the signal.");
        }
        Check(Math.Abs(buffer.OutputFrames - 48000) <= 2, "44.1 kHz resampling drift.");
        var backlog = new float[9600];
        buffer = new GameAudioBuffer(20);
        buffer.Write(backlog, 2, 48000);
        Check(buffer.BufferedFrames == 960 && buffer.OverflowFrames == 3840, "Audio queue exceeded its limit.");
    }

    private static void ValidateLabels()
    {
        var method = typeof(BomStatusLabels).GetMethod("Name", BindingFlags.Static | BindingFlags.NonPublic);
        foreach (string kind in BomEffectPresentation.Known.Concat(new[] { "HEAL", "STUN", "MISS", "REVIVED" }))
        {
            string label = (string)method.Invoke(null, new object[] { kind, "Vietnamese fallback must not be shown" });
            Check(label.All(character => character <= 127), "Non-English status label: " + kind);
        }
    }

    private static void ValidateGraphicsDetection()
    {
        var method = typeof(LiveKitPublisher).GetMethod("IsSoftwareGraphics",
            BindingFlags.Static | BindingFlags.NonPublic);
        Check((bool)method.Invoke(null, new object[] { "llvmpipe (LLVM)", "Mesa" }), "llvmpipe was not detected.");
        Check(!(bool)method.Invoke(null, new object[] { "NVIDIA GeForce RTX 3060", "NVIDIA Corporation" }),
            "A reported NVIDIA GPU was incorrectly treated as software.");
        Check(!(bool)method.Invoke(null, new object[] { "AMD Radeon", "Mesa" }),
            "Mesa was incorrectly equated to software.");
    }

    private static void ValidateNativeAudioHandles()
    {
        var type = typeof(LiveKitPublisher).GetNestedType("GameMixAudioSource", BindingFlags.NonPublic);
        for (int pass = 0; pass < 8; pass++)
        {
            using var room = new Room();
            var source = (RtcAudioSource)Activator.CreateInstance(type, new object[] { 60u });
            LocalAudioTrack track = null;
            try
            {
                track = LocalAudioTrack.CreateAudioTrack("battle-audio", source, room);
                Check(!track.Handle.IsInvalid, "Native audio track creation failed.");
                Check(!source.AudioProcessingEnabled, "Game mix unexpectedly enabled voice processing.");
                source.Start();
                source.Stop();
            }
            finally
            {
                track?.Handle.Dispose();
                source.Dispose();
                source.Dispose();
            }
            Check(track.Handle.IsClosed, "Audio track handle leaked after cleanup.");
        }
    }
}
