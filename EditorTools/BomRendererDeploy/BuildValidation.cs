using System.IO.Compression;
using System.Text.Json;

namespace BomRendererDeploy;

internal static class BuildValidation
{
    internal static void Validate(string root)
    {
        foreach (string name in new[] { "BomRenderer.x86_64", "UnityPlayer.so",
            "BomRenderer_Data/Plugins/liblivekit_ffi.so", "setup-vps.sh", "run-game.sh", "stop-game.sh",
            "restart-game.sh", "check-status.sh", "Tools/BomRenderer/Deployment/deploy_release.py",
            "Tools/BomRenderer/Native/patch-encoder.py", "Tools/BomRenderer/Native/bom_nvenc_probe.inc" })
            if (!File.Exists(Path.Combine(root, name))) throw new InvalidDataException("Incomplete build: " + name);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "build-manifest.json")));
        if (manifest.RootElement.GetProperty("schema").GetInt32() != 1) throw new InvalidDataException("Unsupported build manifest.");
        foreach (var file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            string relative = file.GetProperty("path").GetString()!;
            CheckPath(relative);
            string path = Path.GetFullPath(Path.Combine(root, relative));
            if (!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase) || Deployment.Hash(path) != file.GetProperty("sha256").GetString())
                throw new InvalidDataException("Build hash mismatch: " + relative);
        }
    }

    internal static void ValidateArchive(string archive, string root)
    {
        using var zip = ZipFile.OpenRead(archive);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "build-manifest.json")));
        var expected = document.RootElement.GetProperty("files").EnumerateArray().ToDictionary(
            item => item.GetProperty("path").GetString()!, item => item.GetProperty("sha256").GetString()!);
        expected.Add("build-manifest.json", Deployment.Hash(Path.Combine(root, "build-manifest.json")));
        var seen = new HashSet<string>();
        foreach (var entry in zip.Entries)
        {
            CheckPath(entry.FullName);
            if (!seen.Add(entry.FullName) || !expected.TryGetValue(entry.FullName, out string? hash))
                throw new InvalidDataException("Unexpected or duplicate ZIP entry: " + entry.FullName);
            using var source = entry.Open();
            string actual = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(source)).ToLowerInvariant();
            if (hash != actual) throw new InvalidDataException("ZIP hash mismatch: " + entry.FullName);
        }
        if (seen.Count != expected.Count) throw new InvalidDataException("Incomplete archive; rebuild Linux Player.");
    }

    internal static void CheckPath(string path)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        if (path.StartsWith('/') || path.Contains('\\') || path.Split('/').Contains("..") ||
            (name.StartsWith("renderer.env") && name != "renderer.env.example") ||
            name.StartsWith("bomrenderer.local.json") ||
            new[] { ".env", ".ppk", ".pem", ".key" }.Contains(Path.GetExtension(name)))
            throw new InvalidDataException("Unsafe/private release entry.");
    }
}
