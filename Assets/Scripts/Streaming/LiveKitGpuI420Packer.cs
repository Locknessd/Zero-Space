using System;
using LiveKit;
using LiveKit.Proto;
using Unity.Collections;
using UnityEngine;

/// <summary>GPU BT.601 limited-range packing. Readback still transfers planar bytes to CPU memory.</summary>
public sealed class LiveKitGpuI420Packer : IDisposable
{
    private readonly ComputeShader shader;
    private readonly int kernel;
    private readonly int width;
    private readonly int height;
    private readonly int wordCount;
    public int BufferBytes => wordCount * 4;

    public LiveKitGpuI420Packer(int width, int height)
    {
        if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
            throw new ArgumentException("I420 requires positive even dimensions.");
        this.width = width;
        this.height = height;
        wordCount = checked((width * height * 3 / 2 + 3) / 4);
        var asset = Resources.Load<ComputeShader>("Streaming/PackI420");
        if (!asset) throw new InvalidOperationException("Missing GPU I420 packing shader.");
        shader = UnityEngine.Object.Instantiate(asset);
        try { kernel = shader.FindKernel("PackI420"); }
        catch
        {
            Dispose();
            throw;
        }
    }

    public ComputeBuffer CreateBuffer() => new ComputeBuffer(wordCount, sizeof(uint), ComputeBufferType.Structured);

    public void Pack(RenderTexture source, ComputeBuffer destination)
    {
        if (!source || source.width != width || source.height != height)
            throw new ArgumentException("GPU I420 source dimensions changed.");
        shader.SetInt("_Width", width);
        shader.SetInt("_Height", height);
        shader.SetInt("_WordCount", wordCount);
        shader.SetInt("_EncodeSrgb", source.sRGB ? 1 : 0);
        shader.SetTexture(kernel, "_Source", source);
        shader.SetBuffer(kernel, "_Packed", destination);
        shader.Dispatch(kernel, (wordCount + 255) / 256, 1, 1);
    }

    public static VideoBufferInfo FrameInfo(NativeArray<byte> bytes, int width, int height)
    {
        return PlanarVideoFrameInfo.CreateI420(bytes, width, height);
    }

    public void Dispose()
    {
        if (!shader) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(shader);
        else UnityEngine.Object.DestroyImmediate(shader);
    }
}
