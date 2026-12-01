using System.Text.Json;
using System.Text.RegularExpressions;

namespace BomRendererDeploy;

internal sealed class Request
{
    public string Action { get; set; } = "deploy";
    public string Host { get; set; } = "";
    public int Port { get; set; } = 22;
    public string User { get; set; } = "root";
    public string KeyPath { get; set; } = "";
    public string Passphrase { get; set; } = "";
    public string BuildPath { get; set; } = "";
    public string RemotePath { get; set; } = "/workspace/bom-renderer";
    public string EnvPath { get; set; } = "";
    public bool ReplaceEnv { get; set; }
    public bool Boot { get; set; }
}

internal static class Program
{
    internal static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    internal static readonly List<string> Secrets = [];
    private static readonly object OutputLock = new();

    internal static void Write(object value)
    {
        lock (OutputLock) Console.WriteLine(JsonSerializer.Serialize(value));
    }

    internal static string Sanitize(string value)
    {
        foreach (string secret in Secrets.Where(s => s.Length > 3)) value = value.Replace(secret, "[REDACTED]");
        value = Regex.Replace(value, @"eyJ[\w-]+\.[\w-]+\.[\w-]+", "[JWT REDACTED]");
        return Regex.Replace(value, @"(?i)((?:token|secret|password|passphrase)\s*[=:]\s*)[^\s,;]+",
            "$1[REDACTED]");
    }

    internal static void Stage(string stage, string message, string status = "running", double progress = -1) =>
        Write(new { type = "stage", stage, status, message = Sanitize(message), progress });

    internal static string Forward(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (root.GetProperty("type").GetString() == "stage")
            {
                Stage(root.GetProperty("stage").GetString()!, root.GetProperty("message").GetString()!,
                    root.GetProperty("status").GetString()!);
                return "";
            }
            if (root.GetProperty("type").GetString() == "result")
            {
                string status = root.GetProperty("result").GetProperty("status").GetString() ?? "unverified";
                if (root.GetProperty("result").TryGetProperty("simulcast", out var simulcast))
                    Write(new { type = "layers", data = simulcast.Clone() });
                Stage("Health Checks", line, status);
                return status;
            }
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException) { }
        Stage("Remote", line);
        return "";
    }

    private static int Main()
    {
        try
        {
            string line = Console.ReadLine() ?? throw new InvalidOperationException("Missing private stdin request.");
            Request request = JsonSerializer.Deserialize<Request>(line, Json) ?? throw new InvalidDataException();
            Secrets.Add(request.Passphrase);
            if (!string.IsNullOrEmpty(request.EnvPath))
            {
                foreach (string assignment in File.ReadLines(request.EnvPath))
                {
                    int split = assignment.IndexOf('=');
                    if (split > 0 && Regex.IsMatch(assignment[..split], "token|secret|password", RegexOptions.IgnoreCase))
                        Secrets.Add(assignment[(split + 1)..].Trim().Trim('\'', '"'));
                }
            }
            using var transport = new Transport(request);
            if (request.Action == "deploy") new Deployment(transport, request).Run();
            else transport.Control(request);
            return 0;
        }
        catch (Exception error)
        {
            Stage("Deployment", error.Message, "failed");
            return 1;
        }
    }
}
