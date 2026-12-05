using System;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static partial class BomDeployPackaging
{
    // Keep prebuilt native bytes outside Assets and Git; install only into the finished Player output.
    internal static string AutoNativeArtifact()
    {
        var profile = JObject.Parse(File.ReadAllText("Tools/BomRenderer/stream-profile.json"));
        if (profile.Value<string>("runtimeVariant") != "AUTO") return null;
        const string receipt = "Library/BomRendererNativeArtifact.json";
        if (!File.Exists(receipt))
            throw new BuildFailedException("AUTO needs the verified dual-mode native FFI receipt: " + receipt);
        var entry = JObject.Parse(File.ReadAllText(receipt));
        string plugin = entry.Value<string>("path");
        string proof = entry.Value<string>("validationReport");
        if (string.IsNullOrEmpty(plugin) || string.IsNullOrEmpty(proof) ||
            !File.Exists(plugin) || !File.Exists(proof))
            throw new BuildFailedException("The AUTO native artifact or its validation report is missing.");
        var report = JObject.Parse(File.ReadAllText(proof));
        if (report.Value<string>("sha256") != HashFile(plugin) || report.Value<int>("policyAbi") != 1 ||
            report.Value<int>("simulcastAbi") != 2 || report.Value<int>("exact480Contract") != 1 ||
            !report.Value<bool>("nvencCompiled") || report.Value<int>("softwareSimulcastAbi") != 1 ||
            !report.Value<bool>("cpuOnlyHostEagerLoadVerified") ||
            report["abi"]?.Value<string>("hostGlibc") != "2.35" ||
            report["abi"]?.Value<bool>("eagerLoadVerified") != true)
            throw new BuildFailedException("AUTO native FFI has no matching NVENC/software/clean-CPU ABI attestation.");
        var symbols = ElfExports(plugin);
        foreach (string symbol in new[] { "livekit_bom_encoder_policy_v1", "livekit_bom_simulcast_v2",
            "livekit_bom_simulcast_480_contract_v1", "livekit_bom_software_simulcast_v1",
            "livekit_bom_pipeline_metrics_v1", "livekit_bom_nvenc_v1" })
            if (!symbols.Contains(symbol)) throw new BuildFailedException("AUTO FFI export missing: " + symbol);
        return plugin;
    }

    // Compile the graphical Player once. CPU/GPU share gameplay and differ in explicit deployment policy.
    internal static void CreateCpuVariant(string gpuOutput, BuildReport report)
    {
        string cpuOutput = gpuOutput + "-CPU";
        if (Directory.Exists(cpuOutput))
        {
            string previousManifest = Path.Combine(cpuOutput, "build-manifest.json");
            if (!File.Exists(previousManifest) ||
                JObject.Parse(File.ReadAllText(previousManifest)).Value<string>("runtimeVariant") != "CPU")
                throw new BuildFailedException("CPU output is not an owned CPU package; choose a clean output folder.");
            if (File.Exists(Path.Combine(cpuOutput, "renderer.env")) ||
                File.Exists(Path.Combine(cpuOutput, "setup-state.json")) ||
                File.Exists(Path.Combine(cpuOutput, "BomRenderer.local.json")))
                throw new BuildFailedException("CPU output contains runtime state; choose a clean output folder.");
            // Preserve the previous package. Do not recursively delete a computed Windows path.
            Directory.Move(cpuOutput, cpuOutput + ".previous-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfff"));
        }
        Directory.CreateDirectory(cpuOutput);
        foreach (string source in ReleaseFiles(gpuOutput))
        {
            string relative = source.Substring(gpuOutput.Length + 1);
            RejectPrivatePath(relative);
            string target = Path.Combine(cpuOutput, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(source, target);
        }
        StampCpuVariant(cpuOutput);
        WriteManifest(cpuOutput, report);
        WriteArchive(cpuOutput);
        File.WriteAllText("Library/BomRendererLatestCpuBuild.txt", cpuOutput);
        Debug.Log("[BOM Package] GPU: " + gpuOutput + "; CPU: " + cpuOutput +
            ". CPU uses llvmpipe/OpenH264; neither package implies measured 60 FPS.");
    }

    internal static void StampCpuVariant(string output)
    {
        var utf8 = new UTF8Encoding(false);
        string tools = Path.Combine(output, "Tools/BomRenderer");
        string profilePath = Path.Combine(tools, "stream-profile.json");
        var profile = JObject.Parse(File.ReadAllText(profilePath));
        profile["id"] = "bom-cpu-1080-720-480-v2-20261204";
        profile["runtimeVariant"] = "CPU";
        profile["encoderPolicy"] = "SOFTWARE";
        profile["renderingPolicy"] = "MESA_LLVMPIPE";
        profile["runtimeValidation"] = "PENDING_VM_VALIDATION";
        File.WriteAllText(profilePath, profile.ToString(), utf8);
        string examplePath = Path.Combine(output, "renderer.env.example");
        var replacements = new JObject {
            ["BOM_STREAM_PROFILE_ID"] = profile.Value<string>("id"), ["BOM_RENDERER_VARIANT"] = "CPU",
            ["LIVEKIT_VIDEO_ENCODER"] = "SOFTWARE", ["LIVEKIT_REQUIRE_HARDWARE"] = "0",
            ["LIVEKIT_REQUIRE_HARDWARE_RENDERING"] = "0", ["BOM_RENDERER_USE_VIRTUALGL"] = "0",
            ["LIBGL_ALWAYS_SOFTWARE"] = "1", ["GALLIUM_DRIVER"] = "llvmpipe",
            ["__GLX_VENDOR_LIBRARY_NAME"] = "mesa"
        };
        replacements["LIVEKIT_PREFERRED_HW_ENCODER"] = "";
        string text = File.ReadAllText(examplePath).Replace("\r\n", "\n");
        foreach (var entry in replacements)
        {
            string prefix = entry.Key + "=";
            var lines = text.Split('\n');
            bool found = lines.Any(line => line.StartsWith(prefix, StringComparison.Ordinal));
            text = found ? string.Join("\n", lines.Select(line => line.StartsWith(prefix, StringComparison.Ordinal)
                ? prefix + entry.Value : line)) : text.TrimEnd() + "\n" + prefix + entry.Value + "\n";
        }
        text = "# CPU-ONLY: Mesa llvmpipe rendering + OpenH264; no NVIDIA/CUDA required.\n" +
            "# 1080p/720p/480p at 60 FPS are targets, not a CPU throughput guarantee.\n" + text;
        text = text.Replace("Three required NVENC layers", "Three required OpenH264 layers")
            .Replace("Actual GPU encoding", "Actual software encoding")
            .Replace("This environment uses VirtualGL egl0. Verify it selects NVIDIA under the renderer user.",
                "CPU package uses authenticated Xvfb + Mesa llvmpipe; VirtualGL remains disabled.");
        File.WriteAllText(examplePath, text, utf8);
        File.WriteAllText(Path.Combine(tools, "renderer.env.example"), text, utf8);
        File.WriteAllText(Path.Combine(output, "renderer-flavor"), "CPU\n", utf8);
        File.WriteAllText(Path.Combine(tools, "renderer-flavor"), "CPU\n", utf8);
        string bundlePath = Path.Combine(tools, "native-tools.manifest.json");
        var bundle = JObject.Parse(File.ReadAllText(bundlePath));
        bundle["files"]["stream-profile.json"] = HashFile(profilePath);
        File.WriteAllText(bundlePath, bundle.ToString(), utf8);
    }
}
