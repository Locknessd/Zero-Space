using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Explicit renderer builds only. Never saves/reconfigures the user's scenes or uploads a build.</summary>
public static class BomRendererBuild
{
    private static readonly string[] Scenes = {
        "Assets/Scenes/LoadingScene.unity", "Assets/Scenes/BattleScene.unity"
    };

    [MenuItem("Tools/Streaming/BOM/Build Windows Renderer")]
    public static void Windows() => Interactive(BuildTarget.StandaloneWindows64);

    [MenuItem("Tools/Streaming/BOM/Build Linux Renderer (Auto GPU or CPU)")]
    public static void Linux() => Interactive(BuildTarget.StandaloneLinux64);

    [MenuItem("Tools/Streaming/BOM/Build Linux Diagnostic Renderer")]
    public static void LinuxDiagnostic() => Interactive(BuildTarget.StandaloneLinux64,
        BuildOptions.Development | BuildOptions.AllowDebugging);

    public static void BatchWindows() => Build(BuildTarget.StandaloneWindows64, OutputArgument());
    public static void BatchLinux() => Build(BuildTarget.StandaloneLinux64, OutputArgument());
    public static void BuildLinuxTo(string output) => Build(BuildTarget.StandaloneLinux64, output);
    public static void BuildWindowsTo(string output) => Build(BuildTarget.StandaloneWindows64, output);

    private static void Interactive(BuildTarget target, BuildOptions options = BuildOptions.None)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        string output = EditorUtility.OpenFolderPanel("Choose renderer build output", "Builds", "");
        if (!string.IsNullOrEmpty(output)) Build(target, output, options);
    }

    private static string OutputArgument()
    {
        var arguments = Environment.GetCommandLineArgs();
        int index = Array.IndexOf(arguments, "-bomBuildOutput");
        if (index < 0 || index + 1 >= arguments.Length)
            throw new ArgumentException("Pass -bomBuildOutput with an output directory outside Assets.");
        return arguments[index + 1];
    }

    private static void Build(BuildTarget target, string output, BuildOptions options = BuildOptions.None)
    {
        var group = BuildTargetGroup.Standalone;
        if (!BuildPipeline.IsBuildTargetSupported(group, target))
            throw new InvalidOperationException("Install " + target + " Build Support in Unity Hub first.");
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        output = Path.GetFullPath(output).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        foreach (string source in new[] { "Assets", "Packages", "ProjectSettings", "Library" })
        {
            string protectedPath = Path.Combine(root, source);
            if (output.Equals(protectedPath, StringComparison.OrdinalIgnoreCase) ||
                output.StartsWith(protectedPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Build output must be outside Unity source/cache directories.");
        }
        if (output.Equals(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Choose a build output folder, not the project root.");
        foreach (string scene in Scenes)
            if (!File.Exists(scene)) throw new FileNotFoundException("Required scene missing", scene);
        if (target == BuildTarget.StandaloneLinux64) BomDeployPackaging.AutoNativeArtifact();
        using var graphics = new BomRendererGraphicsScope(target);
        // Deployment configuration is deliberately blank. Credentials are never copied out of the project.
        Directory.CreateDirectory(output);
        BuildReport report;
        SessionState.SetBool("BOM.RendererBuild", true);
        try
        {
            report = BuildPipeline.BuildPlayer(new BuildPlayerOptions {
                scenes = Scenes, target = target,
                subtarget = (int)StandaloneBuildSubtarget.Player,
                locationPathName = Path.Combine(output, target == BuildTarget.StandaloneLinux64
                    ? "BomRenderer.x86_64" : "BomRenderer.exe"), options = options
            });
        }
        finally { SessionState.SetBool("BOM.RendererBuild", false); }
        if (report.summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("Renderer build failed: " + report.summary.result);
        // Linux postprocessor already produced the validated archive. Do not mutate it afterwards.
        if (target == BuildTarget.StandaloneLinux64) return;
        File.Copy("BomRenderer.example.json", Path.Combine(output, "BomRenderer.example.json"), true);
        foreach (string file in new[] { "run-renderer.sh", "renderer.env.example", "bom-renderer.service",
            "debug-linux-startup.sh", "observe-renderer.sh", "probe-publisher-token.py", "inspect-renderer-gpu.sh",
            "start.sh", "load-renderer-env.sh", "update-renderer-env.py", "bom-renderer.supervisor.conf",
            "run-game.sh", "setup-vps.sh", "verify-vm-nvenc.sh", "verify-vm-drivers.py",
            "capture-vm-metrics.sh", "stop-renderer.sh" })
            File.Copy(Path.Combine("Tools/BomRenderer", file), Path.Combine(output, file), true);
        string nativeHelpers = Path.Combine(output, "Native");
        Directory.CreateDirectory(nativeHelpers);
        // Native build source stays in the repository/tooling bundle, outside the Player output.
        foreach (string file in new[] { "README.md" })
            File.Copy(Path.Combine("Tools/BomRenderer/Native", file), Path.Combine(nativeHelpers, file), true);
        Debug.Log("[BOM] Renderer built: " + output + ". Supply runtime credentials on the renderer host.");
    }
}

/// <summary>Rejects incompatible native binaries and exports facts/symbols for Linux crash reports.</summary>
public sealed class BomLinuxBuildDiagnostics : IPreprocessBuildWithReport
{
    [Serializable]
    private sealed class NativePlugin
    {
        public string path;
        public string cpu;
        public bool preload;
    }

    [Serializable]
    private sealed class PluginAudit
    {
        public string unity;
        public NativePlugin[] nativePlugins;
    }

    [Serializable]
    private sealed class Audit
    {
        public string unity;
        public string target;
        public string requestedSubtarget;
        public string scriptingBackend;
        public string meshDeformation;
        public bool automaticGraphicsApi;
        public string[] graphicsApis;
        public string unityPlayerSha256;
        public string[] symbolFiles;
        public NativePlugin[] nativePlugins;
    }

    public int callbackOrder => -100;

    public void OnPreprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneLinux64) return;
        if (report.summary.GetSubtarget<StandaloneBuildSubtarget>() != StandaloneBuildSubtarget.Player)
            throw new BuildFailedException("BOM streaming requires a graphical Linux Player, not Dedicated Server.");
        ValidatePlugins();
    }

    [MenuItem("Tools/Streaming/BOM/Validate Linux Native Plugins")]
    public static void Validate()
    {
        var plugins = ValidatePlugins();
        Directory.CreateDirectory("Temp/BomLinuxCrashReview");
        File.WriteAllText("Temp/BomLinuxCrashReview/native-plugin-audit.json",
            JsonUtility.ToJson(new PluginAudit { unity = Application.unityVersion, nativePlugins = plugins }, true));
        Debug.Log("[BOM Linux] Native plugin audit passed: " + plugins.Length + " Linux x86_64 plugin(s).");
    }

    private static NativePlugin[] ValidatePlugins()
    {
        var result = new List<NativePlugin>();
        foreach (var plugin in PluginImporter.GetAllImporters())
        {
            if (!plugin.isNativePlugin || !plugin.GetCompatibleWithPlatform(BuildTarget.StandaloneLinux64))
                continue;
            var header = new byte[20];
            string physical = plugin.assetPath;
            if (physical.StartsWith("Packages/", StringComparison.Ordinal))
            {
                var package = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(physical);
                if (package == null) throw new BuildFailedException("Cannot locate plugin package: " + physical);
                physical = Path.Combine(package.resolvedPath, physical.Substring(package.assetPath.Length + 1));
            }
            using (var input = File.OpenRead(physical))
            {
                if (input.Read(header, 0, header.Length) != header.Length ||
                    header[0] != 0x7f || header[1] != 'E' || header[2] != 'L' || header[3] != 'F' ||
                    header[4] != 2 || header[5] != 1 || header[18] != 0x3e || header[19] != 0)
                    throw new BuildFailedException("Linux plugin is not an x86_64 ELF binary: " + plugin.assetPath);
            }
            string cpu = plugin.GetPlatformData(BuildTarget.StandaloneLinux64, "CPU");
            if (!string.IsNullOrEmpty(cpu) && cpu != "x86_64")
                throw new BuildFailedException("Linux native plugin CPU must be x86_64: " + plugin.assetPath);
            result.Add(new NativePlugin { path = plugin.assetPath, cpu = cpu, preload = plugin.isPreloaded });
        }
        return result.ToArray();
    }

    public static void Export(string output, BuildReport report)
    {
        var backend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.Standalone);
        string configuration = (report.summary.options & BuildOptions.Development) != 0
            ? "development" : "nondevelopment";
        string variation = "linux64_player_" + configuration + "_" +
            (backend == ScriptingImplementation.Mono2x ? "mono" : "il2cpp");
        string source = Path.Combine(EditorApplication.applicationContentsPath, "PlaybackEngines",
            "LinuxStandaloneSupport", "Variations", variation);
        string engine = Path.Combine(output, "UnityPlayer.so");
        string sourceEngine = Path.Combine(source, "UnityPlayer.so");
        bool matchingEngine = File.Exists(engine) && File.Exists(sourceEngine) && Hash(engine) == Hash(sourceEngine);
        var symbols = new List<string>();
        foreach (string name in new[] { "UnityPlayer_s.debug", "LinuxPlayer_s.debug" })
        {
            string path = Path.Combine(source, name);
            if (!matchingEngine || !File.Exists(path)) continue;
            File.Copy(path, Path.Combine(output, name), true);
            symbols.Add(name);
        }
        if (symbols.Count == 0)
            Debug.LogWarning("[BOM Linux] Matching engine debug files were not found in the installed module.");
        var audit = new Audit {
            unity = Application.unityVersion,
            target = report.summary.platform.ToString(),
            requestedSubtarget = report.summary.GetSubtarget<StandaloneBuildSubtarget>().ToString(),
            scriptingBackend = backend.ToString(),
            meshDeformation = PlayerSettings.meshDeformation.ToString(),
            automaticGraphicsApi = PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneLinux64),
            graphicsApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneLinux64)
                .Select(api => api.ToString()).ToArray(),
            unityPlayerSha256 = File.Exists(engine) ? Hash(engine) : "",
            symbolFiles = symbols.ToArray(),
            nativePlugins = ValidatePlugins()
        };
        File.WriteAllText(Path.Combine(output, "linux-build-audit.json"), JsonUtility.ToJson(audit, true));
    }

    private static string Hash(string path)
    {
        using var hash = SHA256.Create();
        using var input = File.OpenRead(path);
        return BitConverter.ToString(hash.ComputeHash(input)).Replace("-", "").ToLowerInvariant();
    }
}
