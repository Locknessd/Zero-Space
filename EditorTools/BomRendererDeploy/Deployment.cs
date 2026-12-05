using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace BomRendererDeploy;

internal sealed class Deployment(Transport transport, Request request)
{
    private static string Q(string text) => Transport.Quote(text);

    internal static string RemoteRoot(string path)
    {
        if (!path.StartsWith('/') || path.EndsWith('/') || path.Split('/').Length < 3 ||
            path.Split('/').Any(part => part is ".." or ".") ||
            !Regex.IsMatch(path, @"^/[a-zA-Z0-9_./-]+$") ||
            new[] { "/usr/local", "/var/lib", "/var/log", "/etc/systemd" }.Contains(path))
            throw new ArgumentException("Choose a dedicated absolute Linux path using letters, digits, /, -, _ or dots.");
        return path;
    }

    internal void Run()
    {
        string stable = RemoteRoot(request.RemotePath);
        string build = Path.GetFullPath(request.BuildPath);
        Program.Stage("Build Validation", "Validating local manifest and every release hash.");
        BuildValidation.Validate(build);
        string archive = build.TrimEnd(Path.DirectorySeparatorChar) + ".zip";
        BuildValidation.ValidateArchive(archive, build);
        string hash = Hash(archive);
        string user = transport.Run("id -un").Trim();
        if (!Regex.IsMatch(user, @"^[a-z_][a-z0-9_-]*[$]?$")) throw new InvalidDataException("Invalid remote user.");
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(build, "build-manifest.json")));
        bool cpu = manifest.RootElement.TryGetProperty("runtimeVariant", out var flavor) && flavor.GetString() == "CPU";
        bool auto = flavor.ValueKind == JsonValueKind.String && flavor.GetString() == "AUTO";
        Program.Stage(auto ? "AUTO Renderer" : cpu ? "CPU Renderer" : "GPU Detection", transport.Run(cpu || auto
            ? "cat /etc/os-release; uname -m; getconf _NPROCESSORS_ONLN"
            : "cat /etc/os-release; nvidia-smi --query-gpu=name,driver_version --format=csv,noheader"));
        string bootstrap = ". /etc/os-release; case \"$ID:$VERSION_ID\" in ubuntu:22.04|ubuntu:24.04) ;; *) exit 2;; esac; " +
            "command -v python3 >/dev/null || { apt-get update && apt-get install -y --no-install-recommends python3; }";
        transport.Run(transport.Privilege + "bash -c " + Q(bootstrap), true, 600);
        string releases = stable + ".releases";
        transport.Run(transport.Privilege + "install -d -m 700 -o " + Q(user) + " " + Q(releases));
        string uploaded = releases + "/upload-" + hash + ".zip";
        Upload(archive, uploaded, hash);
        string stage = releases + "/release-" + hash[..12] + "-" + Guid.NewGuid().ToString("N")[..8];
        string extract = "import pathlib,zipfile,stat; p=pathlib.Path(" + JsonSerializer.Serialize(stage) + "); " +
            "z=zipfile.ZipFile(" + JsonSerializer.Serialize(uploaded) + "); " +
            "assert sum(i.file_size for i in z.infolist())<32*1024**3; " +
            "assert len(z.namelist())==len(set(z.namelist())); " +
            "assert all(not pathlib.PurePosixPath(i.filename).is_absolute() and " +
            "'..' not in pathlib.PurePosixPath(i.filename).parts and chr(92) not in i.filename and " +
            "not stat.S_ISLNK(i.external_attr>>16) for i in z.infolist()); p.mkdir(); z.extractall(p)";
        transport.Run("python3 -c " + Q(extract), true, 600);
        string env = "";
        if (!string.IsNullOrEmpty(request.EnvPath))
        {
            env = releases + "/config-" + Guid.NewGuid().ToString("N");
            using (var source = File.OpenRead(request.EnvPath))
            using (var target = transport.Sftp.Open(env, FileMode.CreateNew, FileAccess.Write))
            {
                transport.Sftp.ChangePermissions(env, 600);
                source.CopyTo(target);
            }
        }
        string command = transport.Privilege + "python3 " + Q(stage + "/Tools/BomRenderer/Deployment/deploy_release.py") +
            " --stage " + Q(stage) + " --stable " + Q(stable) + " --user " + Q(user);
        if (env.Length > 0) command += " --env " + Q(env);
        if (request.ReplaceEnv) command += " --replace-env";
        if (request.Boot) command += " --boot";
        RunTransaction(stage, command);
    }

    private void RunTransaction(string stage, string command)
    {
        string result = stage + "/deployment.exit";
        string log = stage + "/deployment.log";
        string job = command + "; result=$?; printf '%s\\n' \"$result\" > " + Q(result) + "; exit \"$result\"";
        // Detached transaction owns activation/rollback even if Windows or SSH disconnects.
        transport.Run("nohup bash -c " + Q(job) + " > " + Q(log) + " 2>&1 < /dev/null &");
        long offset = 0;
        string health = "unverified";
        Program.Stage("Dependency Installation", "Remote transaction started; it continues safely after SSH disconnect.");
        DateTime deadline = DateTime.UtcNow.AddHours(2);
        while (DateTime.UtcNow < deadline)
        {
            Thread.Sleep(2000);
            if (transport.Sftp.Exists(log))
            {
                using var stream = transport.Sftp.OpenRead(log);
                stream.Position = offset;
                using var reader = new StreamReader(stream);
                while (reader.ReadLine() is { } line)
                {
                    string measured = Program.Forward(line);
                    if (measured.Length > 0) health = measured;
                }
                offset = stream.Position;
            }
            if (!transport.Sftp.Exists(result)) continue;
            string code = transport.Sftp.ReadAllText(result).Trim();
            if (code != "0") throw new InvalidOperationException("Remote transaction failed; inspect sanitized logs/rollback result.");
            Program.Stage("Health Checks", "Transaction completed; measured status=" + health +
                ". Frontend reception and 60 FPS acceptance remain unverified.", health);
            return;
        }
        throw new TimeoutException("Monitoring timed out. Remote transaction continues; check deployment.log before retrying.");
    }

    private void Upload(string local, string remote, string hash)
    {
        if (transport.Sftp.Exists(remote) && transport.Run("sha256sum -- " + Q(remote)).StartsWith(hash)) return;
        string partial = remote + ".partial";
        for (int attempt = 0; attempt < 2; attempt++)
        {
            using (var source = File.OpenRead(local))
            using (var target = transport.Sftp.Open(partial, FileMode.OpenOrCreate, FileAccess.Write))
            {
                transport.Sftp.ChangePermissions(partial, 600);
                long offset = attempt == 0 ? Math.Min(target.Length, source.Length) : 0;
                target.SetLength(offset);
                source.Position = target.Position = offset;
                byte[] buffer = new byte[256 * 1024];
                long last = Environment.TickCount64;
                int read;
                while ((read = source.Read(buffer)) > 0)
                {
                    target.Write(buffer, 0, read);
                    if (Environment.TickCount64 - last < 250) continue;
                    Program.Stage("Upload", "Transferring complete build/tools.", progress: (double)source.Position / source.Length);
                    last = Environment.TickCount64;
                }
            }
            if (transport.Run("sha256sum -- " + Q(partial)).StartsWith(hash))
            {
                transport.Sftp.RenameFile(partial, remote);
                Program.Stage("Upload", "Archive SHA256 matches local build.", "done", 1);
                return;
            }
        }
        throw new InvalidDataException("Uploaded archive failed SHA256 verification; no release was activated.");
    }

    internal static string Hash(string path)
    {
        using var source = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant();
    }
}
