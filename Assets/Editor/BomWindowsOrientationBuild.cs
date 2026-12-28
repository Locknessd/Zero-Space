using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Offline D3D11 orientation gate followed by the existing Windows renderer build.</summary>
public static class BomWindowsOrientationBuild
{
    public static void ValidateAndBuild()
    {
        if (SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
            throw new InvalidOperationException("Run the orientation build with -force-d3d11 and graphics enabled.");
        LiveKitPublisherOrientationValidation.Run();
        string report = File.ReadAllText("Temp/LiveKitPublisherOrientation.txt");
        if (report.Contains("FAIL:") || !report.Contains("PASS native I420 854x480") ||
            !report.Contains("PASS: real GPU ring readback"))
            throw new InvalidOperationException("Orientation validation failed; build was not started.\n" + report);
        string output = File.ReadAllText("Temp/FrankRetarget/windows-build-output.txt").Trim();
        BomRendererBuild.BuildWindowsTo(output);
        File.WriteAllText("Temp/FrankRetarget/WindowsOrientationBuild.txt", output + "\n" + report);
    }
}
