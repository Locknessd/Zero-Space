using System.Security.Cryptography;
using System.Text;
using Renci.SshNet;
using Renci.SshNet.Security;

namespace BomRendererDeploy;

internal sealed class Transport : IDisposable
{
    internal SshClient Ssh { get; }
    internal SftpClient Sftp { get; }
    private readonly PrivateKeyFile key;
    internal string Privilege { get; }

    internal Transport(Request request)
    {
        if (string.IsNullOrWhiteSpace(request.Host) || request.Port is < 1 or > 65535)
            throw new ArgumentException("Enter a host and valid SSH port.");
        key = string.IsNullOrEmpty(request.Passphrase)
            ? new PrivateKeyFile(request.KeyPath) : new PrivateKeyFile(request.KeyPath, request.Passphrase);
        var info = new ConnectionInfo(request.Host, request.Port, request.User,
            new PrivateKeyAuthenticationMethod(request.User, new StrongKey(key))) { Timeout = TimeSpan.FromSeconds(30) };
        info.HostKeyAlgorithms.Remove("ssh-rsa");
        foreach (string name in info.KeyExchangeAlgorithms.Keys.Where(n => n.Contains("sha1")).ToArray())
            info.KeyExchangeAlgorithms.Remove(name);
        var trust = new HostTrust(request.Host, request.Port);
        Ssh = new SshClient(info);
        Sftp = new SftpClient(info);
        Ssh.HostKeyReceived += trust.Verify;
        Sftp.HostKeyReceived += trust.Verify;
        Program.Stage("SSH Connection", "Connecting; host key must be verified before authentication.");
        Ssh.Connect();
        Sftp.Connect();
        Program.Stage("Authentication", "SSH key authenticated; private key remains on this computer.", "done");
        Privilege = Run("id -u").Trim() == "0" ? "" : "sudo -n ";
        if (Privilege.Length > 0) Run("sudo -n true");
    }

    internal static string Quote(string value)
    {
        if (value.Any(c => c is '\0' or '\r' or '\n')) throw new ArgumentException("Invalid remote argument.");
        return "'" + value.Replace("'", "'\"'\"'") + "'";
    }

    internal string Run(string command, bool stream = false, int seconds = 60)
    {
        using var remote = Ssh.CreateCommand(command);
        remote.CommandTimeout = TimeSpan.FromSeconds(seconds);
        string output;
        if (stream)
        {
            IAsyncResult pending = remote.BeginExecute();
            var errorRead = Task.Run(() => Read(remote.ExtendedOutputStream));
            output = Read(remote.OutputStream);
            remote.EndExecute(pending);
            errorRead.GetAwaiter().GetResult();
        }
        else output = remote.Execute();
        if (remote.ExitStatus != 0)
            throw new InvalidOperationException("Remote command failed (" + remote.ExitStatus + "): " +
                Program.Sanitize((remote.Error + "\n" + output).TakeLast(6000).Aggregate(new StringBuilder(),
                    (builder, c) => builder.Append(c)).ToString()));
        return output;
    }

    private static string Read(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var output = new StringBuilder();
        while (reader.ReadLine() is { } line)
        {
            Program.Forward(line);
            output.AppendLine(line);
            if (output.Length > 64000) output.Remove(0, output.Length - 32000);
        }
        return output.ToString();
    }

    internal void Control(Request request)
    {
        if (!new[] { "start", "stop", "restart", "status", "logs" }.Contains(request.Action))
            throw new ArgumentException("Unsupported operation.");
        string root = Deployment.RemoteRoot(request.RemotePath);
        string command = Privilege + "python3 " + Quote(root + "/Tools/BomRenderer/Deployment/deploy_cli.py") +
            " " + request.Action + " --root " + Quote(root);
        if (request.Action is "start" or "restart" && request.Boot) command += " --boot";
        if (request.Action == "status") command += "; code=$?; [ \"$code\" -eq 3 ] && exit 0; exit \"$code\"";
        Run(command, true, 180);
        Program.Stage("Command", "Command finished. Check Status for actual media evidence.", "done");
    }

    public void Dispose()
    {
        Sftp.Dispose();
        Ssh.Dispose();
        key.Dispose();
    }

    private sealed class StrongKey(PrivateKeyFile source) : IPrivateKeySource
    {
        // RSA SHA-1 is rejected by modern servers; retain RSA SHA-512/256 or modern EC/Ed25519 keys.
        public IReadOnlyCollection<HostAlgorithm> HostKeyAlgorithms { get; } = source.HostKeyAlgorithms
            .Where(algorithm => algorithm.Name != "ssh-rsa").ToArray();
    }
}
