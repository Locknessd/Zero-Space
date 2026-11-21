using System;
using LiveKit.Proto;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;

namespace LiveKit
{
    /// <summary>Borrowed planar layout. Keep the persistent array alive until synchronous FFI capture returns.</summary>
    public static class PlanarVideoFrameInfo
    {
        public static VideoBufferInfo CreateI420(NativeArray<byte> bytes, int width, int height)
        {
            if (width < 2 || height < 2 || (width & 1) != 0 || (height & 1) != 0)
                throw new ArgumentException("I420 requires positive even dimensions.");
            int ySize = checked(width * height);
            int uvSize = ySize / 4;
            if (!bytes.IsCreated || bytes.Length < ySize + uvSize * 2)
                throw new ArgumentException("I420 frame buffer is too short.");
            ulong pointer;
            unsafe { pointer = (ulong)NativeArrayUnsafeUtility.GetUnsafeReadOnlyPtr(bytes); }
            var info = new VideoBufferInfo
            {
                Type = VideoBufferType.I420,
                Width = (uint)width,
                Height = (uint)height,
                DataPtr = pointer
            };
            info.Components.Add(new VideoBufferInfo.Types.ComponentInfo
                { DataPtr = pointer, Stride = (uint)width, Size = (uint)ySize });
            info.Components.Add(new VideoBufferInfo.Types.ComponentInfo
                { DataPtr = pointer + (ulong)ySize, Stride = (uint)(width / 2), Size = (uint)uvSize });
            info.Components.Add(new VideoBufferInfo.Types.ComponentInfo
                { DataPtr = pointer + (ulong)(ySize + uvSize), Stride = (uint)(width / 2), Size = (uint)uvSize });
            return info;
        }
    }
}
