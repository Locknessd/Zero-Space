using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Every successful graphical Linux build carries the actual project toolchain.</summary>
public sealed class BomDeployBuildProcessor : IPostprocessBuildWithReport
{
    public int callbackOrder => int.MaxValue;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneLinux64) return;
        BomDeployPackaging.Complete(Path.GetDirectoryName(report.summary.outputPath), report);
    }
}

public static partial class BomDeployPackaging
{
    internal static readonly string[] RootScripts = {
        "setup-vps.sh", "run-renderer.sh", "run-game.sh", "stop-game.sh", "restart-game.sh", "check-status.sh",
        "start.sh", "stop-renderer.sh", "load-renderer-env.sh", "renderer.env.example", "verify-vm-nvenc.sh",
        "verify-build-host.py", "verify-vm-drivers.py", "inspect-renderer-gpu.sh", "capture-vm-metrics.sh",
        "renderer-flavor"
    };
    internal static readonly string[] Required = {
        "BomRenderer.x86_64", "UnityPlayer.so", "BomRenderer_Data/Plugins/liblivekit_ffi.so",
        "Tools/BomRenderer/Native/patch-encoder.py", "Tools/BomRenderer/Native/bom_nvenc_probe.inc",
        "Tools/BomRenderer/Native/install-native-plugin.sh", "Tools/BomRenderer/Deployment/deploy_cli.py",
        "Tools/BomRenderer/stream-profile.json", "Tools/BomRenderer/Native/bom_pipeline.rs",
        "Tools/BomRenderer/Native/patch-exact-480.py", "Tools/BomRenderer/Native/materialize-source.py",
        "Tools/BomRenderer/Native/Source/source-manifest.json", "Tools/BomRenderer/Native/Source/livekit-pinned.tar.gz",
        "Tools/BomRenderer/Native/Source/protocol-pinned.tar.gz", "Tools/BomRenderer/Native/Source/libyuv-pinned.tar.gz"
    };

    public static void Complete(string output, BuildReport report)
    {
        output = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Path.GetFileName(report.summary.outputPath) != "BomRenderer.x86_64")
            throw new BuildFailedException("Use BomRenderer.x86_64 as the Linux executable name.");
        if (report.summary.platformGroup != BuildTargetGroup.Standalone)
            throw new BuildFailedException("A graphical Linux Player is required.");
        string source = Path.GetFullPath("Tools/BomRenderer");
        if (!Directory.Exists(source)) throw new BuildFailedException("Missing the source deployment toolchain.");
        foreach (string file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(source.Length + 1);
            if (relative.Split(Path.DirectorySeparatorChar).Any(part =>
                part == "bin" || part == "obj" || part == "__pycache__")) continue;
            if (Path.GetExtension(file) == ".pyc") continue;
            RejectPrivatePath(relative);
            string target = Path.Combine(output, "Tools", "BomRenderer", relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(file, target, true);
        }
        foreach (string name in RootScripts)
            File.Copy(Path.Combine(source, name), Path.Combine(output, name), true);
        File.Copy("BomRenderer.example.json", Path.Combine(output, "BomRenderer.example.json"), true);
        File.Copy("Docs/BOM_ONE_CLICK_DEPLOY.md", Path.Combine(output, "README-DEPLOY.md"), true);
        Directory.CreateDirectory(Path.Combine(output, "Docs"));
        foreach (string name in new[] { "BOM_ONE_CLICK_DEPLOY.md", "BOM_DEPLOY_AUDIT_20261123.md",
            "BOM_VFX_PIPELINE_AUDIT.md", "BOM_COMBAT_FRAME_PACING.md", "NVENC-SOURCE-AUDIT.md",
            "BOM_SIMULCAST480_20261123.md", "BOM_DEPLOY_AUTO.md" })
            File.Copy(Path.Combine("Docs", name), Path.Combine(output, "Docs", name), true);
        BomLinuxBuildDiagnostics.Export(output, report);
        foreach (string required in Required.Concat(RootScripts).Concat(new[] { "README-DEPLOY.md" }))
            if (!File.Exists(Path.Combine(output, required))) throw new BuildFailedException("Missing " + required);
        string native = AutoNativeArtifact();
        if (native != null)
            File.Copy(native, Path.Combine(output, "BomRenderer_Data/Plugins/liblivekit_ffi.so"), true);
        WriteManifest(output, report);
        WriteArchive(output);
        File.WriteAllText("Library/BomRendererLatestBuild.txt", output);
        Debug.Log("[BOM Package] Complete Linux build/tools/manifest/ZIP: " + output +
            ". Native hardware and frontend quality require VM validation.");
    }

    internal static void RejectPrivatePath(string path)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        string extension = Path.GetExtension(name);
        if ((name.StartsWith("renderer.env", StringComparison.Ordinal) && name != "renderer.env.example") ||
            name.StartsWith("bomrenderer.local.json", StringComparison.Ordinal) ||
            extension == ".env" || extension == ".ppk" || extension == ".pem" || extension == ".key")
            throw new BuildFailedException("Private configuration/key cannot be packaged: " + name);
    }
}
