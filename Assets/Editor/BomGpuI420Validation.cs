using System;
using System.Collections;
using System.IO;
using LiveKit.Proto;
using Newtonsoft.Json.Linq;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Real GPU packing checks. Blocking readbacks are confined to this offline Editor validator.</summary>
[InitializeOnLoad]
public static class BomGpuI420Validation
{
    private const string Folder = "Temp/BomGpuI420";
    private static int checks;
    static BomGpuI420Validation() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Folder + ".request") || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        File.Delete(Folder + ".request");
        Validate();
    }

    public static void BuildLinuxAndValidate()
    {
        BomRendererBuild.BatchLinux();
        Validate();
        if (JObject.Parse(File.ReadAllText(Folder + "/validation.json")).Value<string>("status") != "PASS")
            throw new InvalidOperationException("GPU I420 validation failed; do not deploy this build.");
        BomUiV2StreamingValidation.Validate();
        if (JObject.Parse(File.ReadAllText("Temp/BomUiV2/validation.json")).Value<string>("status") != "PASS")
            throw new InvalidOperationException("Publisher/GPU/HUD policy validation failed.");
        const string reports = "Logs/BomGpu1080-20261120";
        Directory.CreateDirectory(reports);
        File.Copy(Folder + "/validation.json", reports + "/gpu-validation.json", true);
        File.Copy("Temp/BomUiV2/validation.json", reports + "/publisher-hud-validation.json", true);
    }

    [MenuItem("Tools/Streaming/BOM/Validate GPU I420 Packing (Offline)")]
    public static void Validate()
    {
        Directory.CreateDirectory(Folder);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O"),
            ["graphicsDevice"] = SystemInfo.graphicsDeviceName,
            ["graphicsApi"] = SystemInfo.graphicsDeviceType.ToString(),
            ["scope"] = "Actual local GPU pixels and FFI planar layout; no VPS/NVENC/publish claim." };
        checks = 0;
        try
        {
            Require(SystemInfo.supportsComputeShaders && SystemInfo.supportsAsyncGPUReadback,
                "GPU compute/readback unavailable in this Editor process.");
            ValidatePixels(RenderTextureReadWrite.Linear);
            ValidatePixels(RenderTextureReadWrite.sRGB);
            ValidateSmallPlanes();
            report["status"] = "PASS";
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        report["checks"] = checks;
        File.WriteAllText(Folder + "/validation.json", report.ToString());
        Debug.Log("[BOM GPU I420] " + report);
    }

    private static void ValidatePixels(RenderTextureReadWrite space)
    {
        const int width = 8;
        const int height = 4;
        var colors = new[] { new Color32(255, 0, 0, 255), new Color32(0, 255, 0, 255),
            new Color32(0, 0, 255, 255), new Color32(91, 137, 211, 255),
            new Color32(255, 255, 255, 255), new Color32(0, 0, 0, 255),
            new Color32(0, 255, 255, 255), new Color32(255, 0, 255, 255) };
        var pixels = new Color32[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) pixels[y * width + x] = colors[(y / 2) * 4 + x / 2];
        var input = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
        var target = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, space);
        using var packer = new LiveKitGpuI420Packer(width, height);
        using var buffer = packer.CreateBuffer();
        try
        {
            input.SetPixels32(pixels);
            input.Apply();
            Require(target.Create(), "Test render texture allocation failed.");
            Graphics.Blit(input, target);
            packer.Pack(target, buffer);
            var rgbaRequest = AsyncGPUReadback.Request(target, 0, TextureFormat.RGBA32);
            var packedRequest = AsyncGPUReadback.Request(buffer);
            rgbaRequest.WaitForCompletion();
            packedRequest.WaitForCompletion();
            Require(!rgbaRequest.hasError && !packedRequest.hasError, "GPU readback failed: " + space);
            var rgba = rgbaRequest.GetData<byte>().ToArray();
            var packed = packedRequest.GetData<byte>().ToArray();
            var expected = Reference(rgba, width, height);
            Require(packed.Length == packer.BufferBytes, "Packed byte count incorrect.");
            for (int index = 0; index < expected.Length; index++)
                Require(Math.Abs(packed[index] - expected[index]) <= 2,
                    "GPU color/plane/orientation mismatch at " + index + " in " + space);
            using var data = new NativeArray<byte>(packed, Allocator.Persistent);
            var info = LiveKitGpuI420Packer.FrameInfo(data, width, height);
            var planes = (IList)typeof(VideoBufferInfo).GetProperty("Components").GetValue(info);
            Require(info.Type == VideoBufferType.I420 && planes.Count == 3 && !info.HasStride,
                "Wrong FFI planar format.");
            Require(PlaneValue(planes, 0, "Size") == 32 && PlaneValue(planes, 1, "Size") == 8 &&
                PlaneValue(planes, 2, "Size") == 8 && PlaneValue(planes, 1, "Stride") == 4,
                "Wrong plane sizes/strides.");
            Require(PlaneValue(planes, 1, "DataPtr") == info.DataPtr + 32 &&
                PlaneValue(planes, 2, "DataPtr") == info.DataPtr + 40, "Wrong plane offsets.");
        }
        finally
        {
            target.Release();
            UnityEngine.Object.DestroyImmediate(target);
            UnityEngine.Object.DestroyImmediate(input);
        }
    }

    private static void ValidateSmallPlanes()
    {
        using var packer = new LiveKitGpuI420Packer(2, 2);
        Require(packer.BufferBytes == 8, "Non-word-aligned I420 frames require padded GPU storage.");
        using var bytes = new NativeArray<byte>(8, Allocator.Persistent);
        var info = LiveKitGpuI420Packer.FrameInfo(bytes, 2, 2);
        var planes = (IList)typeof(VideoBufferInfo).GetProperty("Components").GetValue(info);
        Require(PlaneValue(planes, 0, "Size") == 4 && PlaneValue(planes, 1, "Size") == 1 &&
            PlaneValue(planes, 2, "Size") == 1,
            "GPU padding leaked into FFI plane sizes.");
    }

    // The SDK deliberately keeps Google.Protobuf out of predefined assemblies; inspect its collection offline.
    private static ulong PlaneValue(IList planes, int index, string property) =>
        Convert.ToUInt64(planes[index].GetType().GetProperty(property).GetValue(planes[index]));

    private static byte[] Reference(byte[] rgba, int width, int height)
    {
        int ySize = width * height;
        var result = new byte[ySize * 3 / 2];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int index = (y * width + x) * 4;
                result[y * width + x] = (byte)(((66 * rgba[index] + 129 * rgba[index + 1] +
                    25 * rgba[index + 2] + 128) >> 8) + 16);
            }
        for (int y = 0; y < height; y += 2)
            for (int x = 0; x < width; x += 2)
            {
                int r = 2;
                int g = 2;
                int b = 2;
                for (int dy = 0; dy < 2; dy++)
                    for (int dx = 0; dx < 2; dx++)
                    {
                        int index = ((y + dy) * width + x + dx) * 4;
                        r += rgba[index];
                        g += rgba[index + 1];
                        b += rgba[index + 2];
                    }
                r >>= 2;
                g >>= 2;
                b >>= 2;
                int uv = (y / 2) * (width / 2) + x / 2;
                result[ySize + uv] = (byte)(((-38 * r - 74 * g + 112 * b + 128) >> 8) + 128);
                result[ySize + ySize / 4 + uv] = (byte)(((112 * r - 94 * g - 18 * b + 128) >> 8) + 128);
            }
        return result;
    }

    private static void Require(bool condition, string message)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(message);
    }
}
