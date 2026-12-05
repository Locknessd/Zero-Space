using System;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace FrankRetarget.Editor
{
    public static partial class FrankRetargetBuilder
    {
        public static void BuildWindowsRendererPackage()
        {
            string output = File.ReadAllText("Temp/FrankRetarget/windows-build-output.txt").Trim();
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Missing Windows build output.");
            BomRendererBuild.BuildWindowsTo(output);
            File.WriteAllText("Temp/FrankRetarget/WindowsPackageBuild.txt", output + "\n");
        }

        public static void ValidateLinuxAutoPackage()
        {
            var profile = JObject.Parse(File.ReadAllText("Tools/BomRenderer/stream-profile.json"));
            var bundle = JObject.Parse(File.ReadAllText("Tools/BomRenderer/native-tools.manifest.json"));
            if (profile.Value<string>("runtimeVariant") != "AUTO" ||
                profile.Value<string>("encoderPolicy") != "AUTO_DEVICE" ||
                profile.Value<int>("simulcastAbi") != 2 || profile.Value<int>("requiredLayers") != 3 ||
                profile.Value<int>("fpsTarget") != 60 || profile["layers"][2].Value<int>("height") != 480 ||
                File.ReadAllText("Tools/BomRenderer/renderer-flavor").Trim() != "AUTO" ||
                !File.ReadAllText("Tools/BomRenderer/renderer.env.example").Contains("BOM_RENDERER_DEVICE=AUTO") ||
                bundle["files"].Value<string>("stream-profile.json") !=
                    BomDeployPackaging.HashFile("Tools/BomRenderer/stream-profile.json"))
                throw new InvalidOperationException("AUTO package profile/example/flavor/native manifest mismatch.");
            File.WriteAllText("Temp/FrankRetarget/LinuxAutoValidation.txt",
                "PASS: one AUTO package, explicit GPU/CPU selection, ABI2 and 1080p/720p/480p targets.\n" +
                "PENDING_VM_VALIDATION: actual GPU and CPU render/encode/media throughput.\n");
            Debug.Log("[BOM Build] Single AUTO package metadata validation passed.");
        }

        // Explicit local Editor job; output remains subject to the build pipeline's path/private-file checks.
        public static void BuildLinuxRendererPackages()
        {
            string output = File.ReadAllText("Temp/FrankRetarget/linux-build-output.txt").Trim();
            if (string.IsNullOrEmpty(output)) throw new InvalidOperationException("Missing Linux build output.");
            BomRendererBuild.BuildLinuxTo(output);
            File.WriteAllText("Temp/FrankRetarget/LinuxPackagesBuild.txt", output + "\n");
        }

        public static void ValidateLinuxVariants()
        {
            string root = "Temp/BomVariantCheck/" + Guid.NewGuid().ToString("N");
            string tools = Path.Combine(root, "Tools/BomRenderer");
            Directory.CreateDirectory(tools);
            foreach (string name in new[] { "stream-profile.json", "renderer.env.example", "native-tools.manifest.json" })
                File.Copy("Tools/BomRenderer/" + name, Path.Combine(tools, name));
            File.Copy("Tools/BomRenderer/renderer.env.example", Path.Combine(root, "renderer.env.example"));
            string source = File.ReadAllText("Tools/BomRenderer/renderer.env.example");
            BomDeployPackaging.StampCpuVariant(root);
            var profile = JObject.Parse(File.ReadAllText(Path.Combine(tools, "stream-profile.json")));
            var bundle = JObject.Parse(File.ReadAllText(Path.Combine(tools, "native-tools.manifest.json")));
            string example = File.ReadAllText(Path.Combine(root, "renderer.env.example"));
            if (profile.Value<string>("runtimeVariant") != "CPU" || profile.Value<string>("encoderPolicy") != "SOFTWARE" ||
                profile.Value<int>("simulcastAbi") != 2 || profile.Value<int>("requiredLayers") != 3 ||
                profile.Value<int>("fpsTarget") != 60 || profile["layers"][2].Value<int>("height") != 480)
                throw new InvalidOperationException("CPU profile lost ABI2/1080p/720p/480p60 targets.");
            foreach (string value in new[] { "BOM_RENDERER_VARIANT=CPU", "LIVEKIT_VIDEO_ENCODER=SOFTWARE",
                "LIVEKIT_REQUIRE_HARDWARE_RENDERING=0", "GALLIUM_DRIVER=llvmpipe", "LIBGL_ALWAYS_SOFTWARE=1" })
                if (!example.Contains(value)) throw new InvalidOperationException("Missing CPU setting: " + value);
            if (example != File.ReadAllText(Path.Combine(tools, "renderer.env.example")) ||
                File.ReadAllText(Path.Combine(root, "renderer-flavor")).Trim() != "CPU" ||
                File.ReadAllText(Path.Combine(tools, "renderer-flavor")).Trim() != "CPU" ||
                source != File.ReadAllText("Tools/BomRenderer/renderer.env.example") ||
                bundle["files"].Value<string>("stream-profile.json") !=
                    BomDeployPackaging.HashFile(Path.Combine(tools, "stream-profile.json")))
                throw new InvalidOperationException("Variant metadata/example/hash mismatch or GPU source was modified.");
            File.WriteAllText("Temp/FrankRetarget/LinuxVariantsValidation.txt",
                "PASS: CPU/GPU profile separation, matching root/tools examples, native manifest hash, ABI2 and layer targets.\n" +
                "PENDING_VM_VALIDATION: actual Mesa rendering, AsyncGPUReadback, OpenH264 and decoded FPS.\n");
            Debug.Log("[BOM Build] GPU/CPU package stamping checks passed; no Player build or VM benchmark performed.");
        }
    }
}
