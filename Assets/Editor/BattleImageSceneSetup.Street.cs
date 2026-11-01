using System;
using System.IO;
using System.Linq;
using FrankRetarget;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class BattleImageSceneSetup
{
    internal const string StreetDestination = "Assets/Scenes/BattleStreetScene.unity";
    internal const string StreetOutput = "GeneratedAssets/BattleStreetScene";
    const string StreetAssets = "Assets/Rendering/BattleStreetStage";
    const string StreetTexture = "Assets/Sprites/meme_street_panorama_9600x1080.png";

    [MenuItem("Tools/Battle/Street Stage/Create street battle scene")]
    public static void CreateStreet()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Create the street in Edit Mode.");
        Require(!File.Exists(StreetDestination), "The street scene already exists; use Update street stage.");
        Directory.CreateDirectory(StreetOutput);
        var source = SceneManager.GetSceneByPath(Destination);
        bool copied = source.IsValid() && source.isLoaded
            ? EditorSceneManager.SaveScene(source, StreetDestination, true)
            : AssetDatabase.CopyAsset(Destination, StreetDestination);
        Require(copied, "Cannot copy the existing image battle scene.");
        AssetDatabase.ImportAsset(StreetDestination, ImportAssetOptions.ForceSynchronousImport);
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.OpenScene(StreetDestination, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            ConfigureStreet(scene);
            Require(EditorSceneManager.SaveScene(scene), "Cannot save the street battle scene.");
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.Add(new EditorBuildSettingsScene(StreetDestination, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            RouteLoadingScene("BattleStreetScene");
            ValidateStreet(scene);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
        if (!Enumerable.Range(0, SceneManager.sceneCount).Any(index => SceneManager.GetSceneAt(index).isDirty))
            EditorSceneManager.OpenScene(StreetDestination, OpenSceneMode.Single);
    }

    [MenuItem("Tools/Battle/Street Stage/Update street stage")]
    public static void UpdateStreet()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Update the street in Edit Mode.");
        var scene = SceneManager.GetSceneByPath(StreetDestination);
        if (!scene.IsValid() || !scene.isLoaded)
            scene = EditorSceneManager.OpenScene(StreetDestination, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        ConfigureStreet(scene);
        Require(EditorSceneManager.SaveScene(scene), "Cannot save the street stage.");
        ValidateStreet(scene);
    }

    static void ConfigureStreet(Scene scene)
    {
        var game = Components<GameManager>(scene).Single();
        var camera = Components<Camera>(scene).Single(item => item.CompareTag("MainCamera"));
        var previous = Components<BattleImageBackdrop>(scene).SingleOrDefault();
        var existing = Components<StreetBattleStage>(scene).SingleOrDefault();
        var root = previous ? previous.gameObject : existing.gameObject;
        if (previous)
        {
            Object.DestroyImmediate(previous.image.gameObject);
            Object.DestroyImmediate(previous);
        }
        root.name = "Static Street Panorama";
        var stage = existing ? existing : root.AddComponent<StreetBattleStage>();
        stage.battle = game;
        stage.battleCamera = camera;
        SetupCamera(game, camera);
        var director = camera.GetComponent<FrankCinematicCamera>();
        director.streetStage = null;
        director.fixedViewEuler = new Vector3(8f, 180f, 0f);
        director.ResetView();
        director.Apply(0f, true);
        stage.referenceCameraPosition = camera.transform.position;
        stage.referenceFocus = (game.leftCombat.Animator.transform.position +
            game.rightCombat.Animator.transform.position) * .5f;
        stage.referenceFocus.y = 0f;
        stage.texture = ImportStreetTexture();
        BuildStreetGeometry(stage);
        director.streetStage = stage;
        var movement = game.GetComponent<StreetBattleMovement>();
        if (!movement)
            movement = game.gameObject.AddComponent<StreetBattleMovement>();
        movement.battle = game;
        movement.stage = stage;
        movement.allowDepthMovement = true;
        var positioning = new SerializedObject(game.positioningController);
        positioning.FindProperty("lockDepthAxis").boolValue = false;
        positioning.ApplyModifiedPropertiesWithoutUndo();
        var floor = root.transform.Find("Invisible combat floor");
        floor.position = stage.referenceFocus - Vector3.up * .1f;
        floor.GetComponent<BoxCollider>().size = new Vector3(stage.streetWidth, .2f, 20f);
        var shadow = floor.Find("Character shadows");
        shadow.localPosition = Vector3.up * .102f;
        shadow.localScale = new Vector3(stage.streetWidth / 10f, 1f, 2f);
        SetupImageStageLighting(game);
        RenderSettings.fog = false;
        RenderSettings.skybox = null;
        camera.backgroundColor = new Color(.35f, .49f, .55f);
        director.ResetView();
        director.Apply(0f, true);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
    }

    static Texture2D ImportStreetTexture()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(StreetTexture);
        Require(importer != null, "The new street image is missing.");
        importer.maxTextureSize = 8192;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.filterMode = FilterMode.Trilinear;
        importer.anisoLevel = 8;
        importer.textureCompression = TextureImporterCompression.CompressedHQ;
        foreach (string platform in new[] { "Standalone", "WebGL", "Android" })
        {
            var settings = importer.GetPlatformTextureSettings(platform);
            if (!settings.overridden)
                continue;
            settings.maxTextureSize = 8192;
            importer.SetPlatformTextureSettings(settings);
        }
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(StreetTexture);
    }
}
