using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Isolated asset-store style capture; never opens/saves the user's dirty battle scene.</summary>
[InitializeOnLoad]
public static partial class RobotAnimationShowcase
{
    internal const string Root = "Assets/AnimationShowcase";
    internal const string Output = "GeneratedAssets/RobotAnimationShowcase/20261119";
    internal const string Robot = Root + "/RobotHumanoid.fbx";
    internal const int Width = 1920, Height = 1080, Rate = 60;
    private static readonly string Request = "Temp/RobotAnimationShowcase.request";

    static RobotAnimationShowcase() => EditorApplication.update += Poll;

    private static void Poll()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
        string command = File.ReadAllText(Request).Trim();
        File.Delete(Request);
        if (command == "stop") Stop();
        else if (command == "record") Begin();
        else if (command == "preview") Preview();
        else if (command == "models") InspectModels();
        else Audit();
    }

    private static void InspectModels()
    {
        Directory.CreateDirectory(Output);
        var paths = new[] {
            "Assets/Frank_Slash_Pack/Assets/Meshes/Frank_Warrior_Skin.FBX",
            "Assets/Selected/Mugen Tenshin Studio/Samurai Executions/Mesh/PlayerA/PlayerA_Execution_Anims.FBX",
            "Assets/Hovl Studio/White mage spells/Demo scene/Demo scene files/Character.fbx",
            "Assets/InsaneGun_Sword_Set/Animation"
        };
        var report = new JArray();
        foreach (string path in paths)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!model) continue;
            var animator = model.GetComponent<Animator>();
            report.Add(new JObject {
                ["path"] = path,
                ["human"] = animator && animator.avatar && animator.avatar.isHuman,
                ["valid"] = animator && animator.avatar && animator.avatar.isValid,
                ["bones"] = new JArray(model.GetComponentsInChildren<Transform>().Select(t => t.name))
            });
            if (!animator) continue;
            using (var studio = new Studio(model))
            {
                var bounds = new Bounds(Vector3.up, Vector3.zero);
                foreach (var renderer in studio.Character.GetComponentsInChildren<Renderer>())
                    bounds.Encapsulate(renderer.bounds);
                studio.Frame(bounds);
                studio.Render(Output + "/Candidate_" + model.name + ".png");
            }
        }
        File.WriteAllText(Output + "/ModelCandidates.json", report.ToString());
    }

    internal static CombatTripletData[] Moves(GameManager game)
    {
        var moves = Enum.GetValues(typeof(BomWeaponId)).Cast<BomWeaponId>()
            .SelectMany(id => game.BomMoves(PlayerUI.Side.Left, id)).ToList();
        var ultimate = game.BomMove(PlayerUI.Side.Left, null);
        if (ultimate != null) moves.Add(ultimate);
        return moves.GroupBy(move => move.moveName).Select(group => group.First()).ToArray();
    }

    internal static GameManager ReadBattle(out Scene scene)
    {
        scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/BattleScene.unity");
        return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<GameManager>(true)).Single();
    }

    internal static GameObject PrepareRobot()
    {
        Directory.CreateDirectory(Output);
        if (!Directory.Exists(Root))
        {
            Directory.CreateDirectory(Root);
            AssetDatabase.Refresh();
        }
        const string source = "Assets/Hovl Studio/White mage spells/Demo scene/Demo scene files/Character.fbx";
        if (!File.Exists(Robot) && !AssetDatabase.CopyAsset(source, Robot))
            throw new IOException("Could not copy the neutral mannequin model.");
        var importer = (ModelImporter)AssetImporter.GetAtPath(Robot);
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.SaveAndReimport();
        }
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Robot);
        var animator = model.GetComponent<Animator>();
        if (!animator || !animator.avatar || !animator.avatar.isHuman || !animator.avatar.isValid)
            throw new InvalidOperationException("The default mannequin could not create a valid Humanoid avatar.");
        return model;
    }

    [MenuItem("Tools/Animation Showcase/Audit active attacks and default robot")]
    public static void Audit()
    {
        Directory.CreateDirectory(Output);
        var report = new JObject { ["utc"] = DateTime.UtcNow.ToString("O") };
        Scene source = default;
        try
        {
            var robot = PrepareRobot();
            var game = ReadBattle(out source);
            var moves = Moves(game);
            report["robot"] = Robot;
            report["avatarValid"] = robot.GetComponent<Animator>().avatar.isHuman;
            report["vfx"] = new JArray(new[] { game.battleVfx.lightHit, game.battleVfx.bladeSlash }
                .Select(effect => new JObject {
                    ["prefab"] = AssetDatabase.GetAssetPath(effect),
                    ["materials"] = new JArray(effect.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(renderer => renderer.sharedMaterials).Where(material => material)
                        .Distinct().Select(material => new JObject {
                            ["name"] = material.name, ["path"] = AssetDatabase.GetAssetPath(material),
                            ["shader"] = material.shader.name, ["queue"] = material.renderQueue
                        }))
                }));
            report["attacks"] = new JArray(moves.Select(move => new JObject {
                ["name"] = move.moveName, ["weapon"] = move.weapon.ToString(),
                ["clip"] = AssetDatabase.GetAssetPath(move.sourcePair.attack),
                ["sourceDriver"] = AssetDatabase.GetAssetPath(move.sourcePair.attackerDriver),
                ["duration"] = move.sourcePair.attacks ? move.sourcePair.attacks.Duration : move.sourcePair.attack.length,
                ["track"] = move.sourcePair.attacks ? move.sourcePair.attacks.name : "",
                ["weaponPrefab"] = AssetDatabase.GetAssetPath(move.sourcePair.attackerWeaponPrefab),
                ["showWeapon"] = move.sourcePair.showWeapon
            }));
            using (var studio = new Studio(robot))
            {
                studio.Frame(new Bounds(new Vector3(0, 1, 0), new Vector3(2, 2.5f, 2)));
                studio.Render(Output + "/RobotModel.png");
            }
            report["status"] = "PASS";
            Debug.Log("[Robot Showcase] Audit ready: " + moves.Length + " unique active attacks.");
        }
        catch (Exception exception)
        {
            report["status"] = "FAIL";
            report["error"] = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            if (source.IsValid()) EditorSceneManager.ClosePreviewScene(source);
            File.WriteAllText(Output + "/Audit.json", report.ToString());
        }
    }
}
