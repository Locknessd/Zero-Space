using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

public static partial class RobotAnimationShowcase
{
    private static Scene sourceScene;
    private static GameManager game;
    private static Studio studio;
    private static Take take;
    private static CombatTripletData[] moves;
    private static Process encoder;
    private static byte[] bytes;
    private static int moveIndex, frameIndex, frameCount;
    private static int thumbnailFrame;
    private static bool running;
    private static readonly JArray recorded = new JArray();
    private static string videoPath;
    private static Stopwatch timer;

    [MenuItem("Tools/Animation Showcase/Render robot attack previews")]
    public static void Preview()
    {
        Directory.CreateDirectory(Output);
        try
        {
            var model = PrepareRobot();
            var manager = ReadBattle(out var scene);
            try
            {
                var chosen = Moves(manager);
                foreach (var move in chosen.Where(m => m.moveName == "Light_1" || m.moveName == "Heavy_7" ||
                    m.moveName == "combo_02" || m.moveName.Contains("Execution1")))
                {
                    using var view = new Studio(model);
                    using var sample = new Take(view, move, manager.battleSfx.bank, manager.battleVfx);
                    var contacts = BattleHitDamageSequence.ContactTimes(sample.Profile, sample.Duration);
                    float contact = contacts.Length > 0 ? contacts[0] : sample.Duration * .4f;
                    for (float seconds = 0; seconds <= contact + .08f; seconds += 1f / Rate)
                    {
                        sample.Sample(seconds);
                        sample.Vfx.Step(seconds);
                    }
                    sample.CameraFollow();
                    view.Render(Output + "/Preview_" + Safe(move.moveName) + ".png");
                    File.WriteAllText(Output + "/Preview_" + Safe(move.moveName) + ".json", new JObject {
                        ["animation"] = move.moveName, ["contacts"] = new JArray(contacts),
                        ["vfxBursts"] = sample.Vfx.BurstCount, ["trailFrames"] = sample.Vfx.TrailFrames,
                        ["frameBounds"] = sample.FrameBounds, ["floorOffset"] = sample.FloorOffset,
                        ["hips"] = sample.Actor.Pose.targetHips.position.ToString(),
                        ["sourceHips"] = sample.Actor.Pose.sourceHips.position.ToString(),
                        ["hands"] = new JArray(sample.Actor.Pose.limbs.Where(limb => limb.alignGrip)
                            .Select(limb => new JObject {
                                ["name"] = limb.sourceEnd.name,
                                ["sourceGrip"] = limb.SourceGrip.ToString(),
                                ["targetGrip"] = limb.TargetGrip.ToString(),
                                ["sourceWrist"] = limb.sourceEnd.position.ToString(),
                                ["targetWrist"] = limb.end.position.ToString()
                            })),
                        ["weapons"] = new JArray(sample.Actor.Pose.weaponRenderers.Select(renderer => new JObject {
                            ["name"] = renderer.name, ["type"] = renderer.GetType().Name,
                            ["enabled"] = renderer.enabled, ["bounds"] = renderer.bounds.ToString(),
                            ["scale"] = renderer.transform.lossyScale.ToString(),
                            ["bones"] = renderer is SkinnedMeshRenderer skin
                                ? new JArray(skin.bones.Select(bone => bone.name + " " + bone.position)) : new JArray(),
                            ["components"] = new JArray(sample.Actor.activeDriver.GetComponentsInChildren<MonoBehaviour>()
                                .Select(component => component.GetType().Name))
                        }))
                    }.ToString());
                }
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
            File.WriteAllText(Output + "/PreviewStatus.txt", "PASS robot retarget and strict side full-body previews.");
        }
        catch (Exception exception)
        {
            File.WriteAllText(Output + "/PreviewStatus.txt", exception.ToString());
            Debug.LogException(exception);
        }
    }

    [MenuItem("Tools/Animation Showcase/Record each active attack to MP4")]
    public static void Begin()
    {
        if (running || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Use Edit mode with no other showcase recording running.");
        try
        {
            Directory.CreateDirectory(Output + "/Clips");
            Directory.CreateDirectory(Output + "/Thumbnails");
            var robot = PrepareRobot();
            game = ReadBattle(out sourceScene);
            moves = Moves(game);
            moveIndex = 0;
            recorded.Clear();
            bytes = new byte[Width * Height * 3];
            timer = Stopwatch.StartNew();
            running = true;
            EditorApplication.LockReloadAssemblies();
            AssetDatabase.DisallowAutoRefresh();
            Next(robot);
            EditorApplication.update += Tick;
        }
        catch (Exception exception) { Fail(exception); }
    }

    private static void Next(GameObject robot)
    {
        studio = new Studio(robot);
        take = new Take(studio, moves[moveIndex], game.battleSfx.bank, game.battleVfx);
        frameIndex = 0;
        frameCount = Mathf.CeilToInt((take.Duration + 1.2f) * Rate);
        var contacts = BattleHitDamageSequence.ContactTimes(take.Profile, take.Duration);
        thumbnailFrame = Mathf.RoundToInt(((contacts.Length > 0 ? contacts[0] : take.Duration * .4f) + .49f) * Rate);
        videoPath = Output + "/Clips/" + (moveIndex + 1).ToString("00") + "_" + Safe(take.Move.moveName) + ".mp4";
        string ffmpeg = Environment.GetEnvironmentVariable("FFMPEG_PATH");
        if (string.IsNullOrWhiteSpace(ffmpeg))
            ffmpeg = Path.GetFullPath(".git/codex-ko/20261010/ffmpeg/imageio_ffmpeg/binaries/ffmpeg-win-x86_64-v7.1.exe");
        if (!File.Exists(ffmpeg)) throw new FileNotFoundException("Set FFMPEG_PATH to an FFmpeg executable.", ffmpeg);
        encoder = new Process { StartInfo = new ProcessStartInfo(ffmpeg,
            "-y -loglevel error -f rawvideo -pixel_format rgb24 -video_size 1920x1080 -framerate 60 " +
            "-i pipe:0 -vf vflip -an -c:v libx264 -preset fast -crf 18 -pix_fmt yuv420p -movflags +faststart " +
            "\"" + Path.GetFullPath(videoPath) + "\"") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardError = true
            } };
        encoder.Start();
        WriteStatus("RECORDING");
    }

    private static void Tick()
    {
        if (!running) return;
        try
        {
            // Offline deterministic capture: every encoded frame is rendered at its own animation timestamp.
            for (int batch = 0; batch < 3 && running; batch++)
            {
                float time = Mathf.Max(frameIndex / (float)Rate - .45f, 0);
                take.Sample(time);
                take.Vfx.Step(time);
                take.CameraFollow();
                studio.Render();
                if (frameIndex == thumbnailFrame)
                    File.WriteAllBytes(Output + "/Thumbnails/" + (moveIndex + 1).ToString("00") + "_" +
                        Safe(take.Move.moveName) + ".png", studio.Pixels.EncodeToPNG());
                studio.Pixels.GetRawTextureData<byte>().CopyTo(bytes);
                encoder.StandardInput.BaseStream.Write(bytes, 0, bytes.Length);
                frameIndex++;
                if (frameIndex % 120 == 0) WriteStatus("RECORDING");
                if (frameIndex >= frameCount) FinishTake();
            }
        }
        catch (Exception exception) { Fail(exception); }
    }

    private static void FinishTake()
    {
        encoder.StandardInput.Close();
        if (!encoder.WaitForExit(30000)) throw new TimeoutException("FFmpeg did not finish the clip.");
        if (encoder.ExitCode != 0) throw new IOException(encoder.StandardError.ReadToEnd());
        encoder.Dispose();
        encoder = null;
        recorded.Add(new JObject { ["animation"] = take.Move.moveName, ["weapon"] = take.Move.weapon.ToString(),
            ["file"] = videoPath, ["frames"] = frameIndex, ["fps"] = Rate, ["duration"] = frameIndex / (double)Rate,
            ["vfxBursts"] = take.Vfx.BurstCount, ["trailFrames"] = take.Vfx.TrailFrames,
            ["muzzleFlashes"] = take.Vfx.MuzzleCount });
        take.Dispose();
        studio.Dispose();
        take = null;
        studio = null;
        moveIndex++;
        if (moveIndex < moves.Length) Next(AssetDatabase.LoadAssetAtPath<GameObject>(Robot));
        else
        {
            WriteStatus("PASS");
            Stop();
        }
    }

    private static string Safe(string name) => string.Concat(name.Select(c => char.IsLetterOrDigit(c) || c == '_' ? c : '_'));
    private static void WriteStatus(string state) => File.WriteAllText(Output + "/Recording.json", new JObject {
        ["status"] = state, ["take"] = Mathf.Min(moveIndex + 1, moves?.Length ?? 0), ["count"] = moves?.Length ?? 0,
        ["width"] = Width, ["height"] = Height, ["fps"] = Rate,
        ["animation"] = take?.Move.moveName, ["frame"] = frameIndex, ["frameCount"] = frameCount,
        ["elapsedSeconds"] = timer?.Elapsed.TotalSeconds ?? 0, ["clips"] = recorded.DeepClone()
    }.ToString());

    private static void Fail(Exception exception)
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/Error.txt", exception.ToString());
        Debug.LogException(exception);
        Stop();
    }

    public static void Stop()
    {
        EditorApplication.update -= Tick;
        if (encoder != null)
        {
            if (!encoder.HasExited) encoder.Kill();
            encoder.Dispose();
            encoder = null;
        }
        take?.Dispose();
        studio?.Dispose();
        take = null;
        studio = null;
        if (sourceScene.IsValid()) EditorSceneManager.ClosePreviewScene(sourceScene);
        sourceScene = default;
        if (running)
        {
            AssetDatabase.AllowAutoRefresh();
            EditorApplication.UnlockReloadAssemblies();
        }
        running = false;
    }
}
