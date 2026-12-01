using System.Security.Cryptography;
using System.Text.Json;
using Renci.SshNet.Common;

namespace BomRendererDeploy;

internal sealed class HostTrust(string host, int port)
{
    private readonly string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "BomRenderer", "known-hosts.json");
    private byte[]? accepted;

    internal void Verify(object? sender, HostKeyEventArgs args)
    {
        args.CanTrust = false;
        string current = args.HostKeyName + " " + Convert.ToBase64String(args.HostKey);
        if (accepted != null)
        {
            args.CanTrust = CryptographicOperations.FixedTimeEquals(accepted, args.HostKey);
            return;
        }
        var known = File.Exists(path)
            ? JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path)) ?? [] : [];
        string key = host.ToLowerInvariant() + ":" + port;
        known.TryGetValue(key, out string? previous);
        if (previous != current)
        {
            string fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(args.HostKey)).TrimEnd('=');
            Program.Write(new { type = "hostKey", host, port, fingerprint, algorithm = args.HostKeyName,
                changed = previous != null, previous = previous == null ? "unknown" : Fingerprint(previous) });
            string answer = Console.ReadLine() ?? "";
            using JsonDocument decision = JsonDocument.Parse(answer);
            if (!decision.RootElement.TryGetProperty("accept", out var accept) || !accept.GetBoolean())
                throw new InvalidOperationException("SSH host key was rejected. No upload or remote changes were performed.");
            known[key] = current;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(known));
            File.Move(temporary, path, true);
        }
        accepted = args.HostKey.ToArray();
        args.CanTrust = true;
    }

    private static string Fingerprint(string known)
    {
        byte[] bytes = Convert.FromBase64String(known[(known.IndexOf(' ') + 1)..]);
        return "SHA256:" + Convert.ToBase64String(SHA256.HashData(bytes)).TrimEnd('=');
    }
}
