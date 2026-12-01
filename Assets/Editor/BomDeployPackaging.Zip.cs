using System;
using System.IO;
using System.IO.Compression;
using UnityEditor.Build;

public static partial class BomDeployPackaging
{
    internal static void WriteArchive(string output)
    {
        string path = output.TrimEnd(Path.DirectorySeparatorChar) + ".zip";
        string temporary = path + ".incomplete";
        if (File.Exists(temporary)) File.Delete(temporary);
        using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
        {
            foreach (string file in ReleaseFiles(output))
            {
                string name = file.Substring(output.Length + 1).Replace('\\', '/');
                var entry = archive.CreateEntryFromFile(file, name, CompressionLevel.Optimal);
                entry.ExternalAttributes = (0x8000 | (IsExecutable(name) ? 493 : 420)) << 16;
            }
            archive.CreateEntryFromFile(Path.Combine(output, "build-manifest.json"), "build-manifest.json");
        }
        SetUnixCreator(temporary);
        using (var archive = ZipFile.OpenRead(temporary))
        {
            if (archive.GetEntry("build-manifest.json") == null || archive.GetEntry("setup-vps.sh") == null)
                throw new BuildFailedException("Incomplete deployment ZIP.");
        }
        if (File.Exists(path))
        {
            string previous = path + ".before-" + DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ");
            File.Move(path, previous);
        }
        File.Move(temporary, path);
        File.WriteAllText(path + ".sha256", HashFile(path) + "  " + Path.GetFileName(path) + "\n");
    }

    private static void SetUnixCreator(string path)
    {
        using var stream = File.Open(path, FileMode.Open, FileAccess.ReadWrite);
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true);
        long lower = Math.Max(0, stream.Length - 65557);
        long directory = -1;
        for (long offset = stream.Length - 22; offset >= lower; offset--)
        {
            stream.Position = offset;
            if (reader.ReadUInt32() != 0x06054b50) continue;
            stream.Position = offset + 16;
            directory = reader.ReadUInt32();
            break;
        }
        if (directory < 0 || directory == uint.MaxValue)
            throw new BuildFailedException("ZIP64 deployment archives require folder transfer; no incomplete ZIP is accepted.");
        stream.Position = directory;
        while (stream.Position + 46 <= stream.Length && reader.ReadUInt32() == 0x02014b50)
        {
            long entry = stream.Position - 4;
            stream.Position = entry + 5;
            stream.WriteByte(3);
            stream.Position = entry + 28;
            int name = reader.ReadUInt16();
            int extra = reader.ReadUInt16();
            int comment = reader.ReadUInt16();
            stream.Position = entry + 46 + name + extra + comment;
        }
    }
}
