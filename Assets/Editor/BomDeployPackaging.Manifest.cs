using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json.Linq;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static partial class BomDeployPackaging
{
    public static string HashFile(string path)
    {
        using var hash = SHA256.Create();
        using var input = File.OpenRead(path);
        return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }

    internal static void WriteManifest(string output, BuildReport report)
    {
        var files = new JArray();
        foreach (string file in ReleaseFiles(output))
        {
            string relative = file.Substring(output.Length + 1).Replace('\\', '/');
            RejectPrivatePath(relative);
            files.Add(new JObject { ["path"] = relative, ["sha256"] = HashFile(file),
                ["size"] = new FileInfo(file).Length, ["executable"] = IsExecutable(relative) });
        }
        string ffi = Path.Combine(output, "BomRenderer_Data/Plugins/liblivekit_ffi.so");
        string[] copies = Directory.GetFiles(Path.Combine(output, "BomRenderer_Data/Plugins"),
            "liblivekit_ffi.so*", SearchOption.AllDirectories);
        if (copies.Any(path => Path.GetFullPath(path) != Path.GetFullPath(ffi)))
            throw new BuildFailedException("Duplicate FFI under Unity plugin scan paths; backups belong outside the Player.");
        var symbols = ElfExports(ffi);
        var profile = JObject.Parse(File.ReadAllText(Path.Combine(output, "Tools/BomRenderer/stream-profile.json")));
        string variant = profile.Value<string>("runtimeVariant") ?? "GPU";
        string gameData = Path.Combine(output, "BomRenderer_Data/Managed/Assembly-CSharp.dll");
        if (!File.Exists(gameData)) gameData = Path.Combine(output, "BomRenderer_Data/globalgamemanagers");
        var manifest = new JObject {
            ["schema"] = 1,
            ["buildId"] = "bom-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssZ") + "-" +
                HashFile(gameData).Substring(0, 12) + "-" + variant.ToLowerInvariant(),
            ["buildUtc"] = DateTime.UtcNow.ToString("O"), ["unityVersion"] = Application.unityVersion,
            ["target"] = "Linux x86_64 graphical Player", ["applicationVersion"] = Application.version,
            ["runtimeVariant"] = variant,
            ["productionVideoProfile"] = profile,
            ["nativeFfi"] = new JObject {
                ["path"] = "BomRenderer_Data/Plugins/liblivekit_ffi.so", ["sha256"] = HashFile(ffi),
                ["exportedBomSymbols"] = new JArray(symbols.Where(name => name.StartsWith("livekit_bom_"))),
                ["policySymbolPresent"] = symbols.Contains("livekit_bom_encoder_policy_v1"),
                ["simulcastV2SymbolPresent"] = symbols.Contains("livekit_bom_simulcast_v2"),
                ["exact480ContractSymbolPresent"] = symbols.Contains("livekit_bom_simulcast_480_contract_v1"),
                ["pipelineMetricsSymbolPresent"] = symbols.Contains("livekit_bom_pipeline_metrics_v1"),
                ["setupBuildRequired"] = !symbols.Contains("livekit_bom_simulcast_480_contract_v1") ||
                    !symbols.Contains("livekit_bom_pipeline_metrics_v1") ||
                    !symbols.Contains("livekit_bom_encoder_policy_v1") ||
                    (variant == "CPU" || variant == "AUTO") && !symbols.Contains("livekit_bom_software_simulcast_v1"),
                ["productionRuntimeValidation"] = "PENDING VM VALIDATION",
                ["policyRuntimeVerified"] = false, ["nvencRuntimeVerified"] = false,
                ["note"] = "ELF symbol presence is not proof of CUDA/NVENC availability; setup probes the actual VM."
            },
            ["compatibility"] = new JObject { ["supportedTargets"] = new JArray("Ubuntu 22.04", "Ubuntu 24.04"),
                ["testedVmTargets"] = new JArray(), ["nativeGlIbcVerification"] = "required on target VM",
                ["requiredPolicyAbi"] = 1, ["requiredSimulcastAbi"] = 2, ["preferredSimulcastAbi"] = 2,
                ["requiredLayers"] = 3, ["encoderPolicy"] = profile.Value<string>("encoderPolicy") },
            ["files"] = files
        };
        File.WriteAllText(Path.Combine(output, "build-manifest.json"), manifest.ToString());
    }

    internal static IEnumerable<string> ReleaseFiles(string output) => Directory.GetFiles(output, "*",
        SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal).Where(path => {
            string relative = path.Substring(output.Length + 1).Replace('\\', '/');
            string[] parts = relative.Split('/');
            return relative != "build-manifest.json" && relative != "setup-state.json" &&
                relative != "renderer.lock" && !parts.Any(part => part.Contains("DoNotShip") ||
                    part.Equals("logs", StringComparison.OrdinalIgnoreCase) ||
                    part == "__pycache__" || part == "bin" || part == "obj");
        });

    internal static bool IsExecutable(string path) => path.EndsWith(".sh", StringComparison.Ordinal) ||
        path.EndsWith(".so", StringComparison.Ordinal) || path == "BomRenderer.x86_64";

    internal static HashSet<string> ElfExports(string path)
    {
        using var input = File.OpenRead(path);
        using var reader = new BinaryReader(input);
        byte[] header = reader.ReadBytes(64);
        if (header.Length != 64 || header[0] != 127 || header[1] != 'E' || header[2] != 'L' ||
            header[3] != 'F' || header[4] != 2 || header[5] != 1 || BitConverter.ToUInt16(header, 18) != 62)
            throw new BuildFailedException("Native FFI must be ELF x86_64 little endian.");
        long start = checked((long)BitConverter.ToUInt64(header, 40));
        int entrySize = BitConverter.ToUInt16(header, 58);
        int count = BitConverter.ToUInt16(header, 60);
        var sections = new byte[count][];
        for (int i = 0; i < count; i++)
        {
            input.Position = start + i * (long)entrySize;
            sections[i] = reader.ReadBytes(entrySize);
        }
        var result = new HashSet<string>();
        foreach (byte[] section in sections)
        {
            if (section.Length < 64 || BitConverter.ToUInt32(section, 4) != 11) continue;
            int link = checked((int)BitConverter.ToUInt32(section, 40));
            if (link >= sections.Length) throw new BuildFailedException("Invalid ELF string table.");
            byte[] strings = sections[link];
            input.Position = checked((long)BitConverter.ToUInt64(strings, 24));
            byte[] names = reader.ReadBytes(checked((int)BitConverter.ToUInt64(strings, 32)));
            long offset = checked((long)BitConverter.ToUInt64(section, 24));
            long length = checked((long)BitConverter.ToUInt64(section, 32));
            long stride = checked((long)BitConverter.ToUInt64(section, 56));
            if (stride < 24 || length / stride > 1000000) throw new BuildFailedException("Invalid ELF symbols.");
            for (long symbol = 0; symbol < length; symbol += stride)
            {
                input.Position = offset + symbol;
                uint name = reader.ReadUInt32();
                reader.ReadByte();
                reader.ReadByte();
                ushort defined = reader.ReadUInt16();
                if (name >= names.Length || defined == 0) continue;
                int end = Array.IndexOf(names, (byte)0, (int)name);
                if (end > name) result.Add(System.Text.Encoding.UTF8.GetString(names, (int)name, end - (int)name));
            }
        }
        return result;
    }
}
