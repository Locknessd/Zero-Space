using System;
using System.IO;
using System.Runtime.InteropServices;
using LiveKit;
using LiveKit.Internal.FFI;
using LiveKit.Internal.FFI.Requests;
using LiveKit.Proto;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class LiveKitPublisherOrientationValidation
{
    private static void CheckOrientationPolicy()
    {
        int checks = 0;
        foreach (GraphicsDeviceType api in Enum.GetValues(typeof(GraphicsDeviceType)))
            foreach (bool top in new[] { false, true })
                foreach (bool baseline in new[] { false, true })
                {
                    foreach (var platform in new[] { RuntimePlatform.LinuxPlayer, RuntimePlatform.LinuxEditor,
                        RuntimePlatform.OSXPlayer })
                    {
                        if (LiveKitCaptureOrientation.ResolveFlip(baseline, platform, api, top) != baseline)
                            throw new InvalidOperationException("Non-Windows capture policy must remain unchanged.");
                        checks++;
                    }
                }
        if (LiveKitCaptureOrientation.ResolveFlip(true, RuntimePlatform.WindowsPlayer,
            GraphicsDeviceType.Direct3D11, true) || !LiveKitCaptureOrientation.ResolveFlip(true,
            RuntimePlatform.WindowsPlayer, GraphicsDeviceType.OpenGLCore, false))
            throw new InvalidOperationException("Windows correction must follow the actual D3D/top-origin convention.");
        Report.AppendLine("PASS: " + checks + " non-Windows invariance cases; D3D11/OpenGL Windows policy cases.");
    }

    private static void CheckNativeI420(NativeArray<byte> rgba, int width, int height)
    {
        // Diagnostic-only pinned copy. Production retains its existing persistent NativeArray, without this copy.
        var pinned = GCHandle.Alloc(rgba.ToArray(), GCHandleType.Pinned);
        try
        {
            using var request = FFIBridge.Instance.NewRequest<VideoConvertRequest>();
            request.request.Buffer = new VideoBufferInfo {
                Type = VideoBufferType.Rgba, Width = (uint)width, Height = (uint)height,
                Stride = (uint)width * 4, DataPtr = (ulong)pinned.AddrOfPinnedObject().ToInt64()
            };
            request.request.DstType = VideoBufferType.I420;
            request.request.FlipY = false;
            using var response = request.Send();
            FfiResponse result = response;
            var owned = result.VideoConvert.Buffer;
            if (owned == null)
                throw new InvalidOperationException("Native RGBA->I420 conversion failed.");
            using var handle = FfiHandle.FromOwnedHandle(owned.Handle);
            // Keep this Editor diagnostic independent of the SDK's non-auto-referenced Protobuf assembly.
            var planes = (System.Collections.IList)owned.Info.GetType().GetProperty("Components").GetValue(owned.Info);
            if (planes.Count != 3) throw new InvalidOperationException("Native I420 plane layout is invalid.");
            object y = planes[0];
            int stride = Convert.ToInt32(y.GetType().GetProperty("Stride").GetValue(y));
            ulong address = Convert.ToUInt64(y.GetType().GetProperty("DataPtr").GetValue(y));
            var ptr = new IntPtr(unchecked((long)address));
            byte tl = Marshal.ReadByte(ptr, height / 4 * stride + width / 4);
            byte tr = Marshal.ReadByte(ptr, height / 4 * stride + width * 3 / 4);
            byte bl = Marshal.ReadByte(ptr, height * 3 / 4 * stride + width / 4);
            byte br = Marshal.ReadByte(ptr, height * 3 / 4 * stride + width * 3 / 4);
            if (tl <= bl + 20 || br <= tr + 20)
                throw new InvalidOperationException("Native I420 row order disagrees with the RGBA TOP/BOTTOM markers.");
            Report.AppendLine($"PASS native I420 {width}x{height}: Y TOP={tl}/{tr}; BOTTOM={bl}/{br}; FlipY=false.");
        }
        finally { pinned.Free(); }
    }

    private static void SaveCapturedPattern(NativeArray<byte> rgba, int width, int height)
    {
        var image = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            var colors = new Color32[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    colors[(height - 1 - y) * width + x] = Pixel(rgba, "Rgba", width, x, y);
            image.SetPixels32(colors);
            image.Apply();
            Directory.CreateDirectory("Temp/OrientationReview-20261209");
            File.WriteAllBytes($"Temp/OrientationReview-20261209/{width}x{height}.png", image.EncodeToPNG());
        }
        finally { UnityEngine.Object.DestroyImmediate(image); }
    }
}
