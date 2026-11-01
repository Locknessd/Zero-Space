using System;
using System.IO;
using System.Linq;
using FrankRetarget;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static partial class BattleImageSceneSetup
{
    internal const string Source = "Assets/Scenes/BattleScene.unity";
    internal const string Destination = "Assets/Scenes/BattleImageScene.unity";
    internal const string Output = "GeneratedAssets/BattleImageScene";
    const string TexturePath = "Assets/Sprites/Sàn đấu meme giữa đảo bay.png";
    const string MaterialPath = "Assets/Rendering/BattleImageStage/Backdrop.mat";

    [MenuItem("Tools/Battle/Image Stage/Create new battle scene")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Create the image stage outside Play Mode.");
        if (File.Exists(Destination))
            throw new IOException("The image battle scene already exists; open it to edit its settings.");
        Directory.CreateDirectory(Output);
        var source = SceneManager.GetSceneByPath(Source);
        bool copied = source.IsValid() && source.isLoaded
            ? EditorSceneManager.SaveScene(source, Destination, true)
            : AssetDatabase.CopyAsset(Source, Destination);
        if (!copied)
            throw new IOException("Cannot duplicate the current battle scene.");
        AssetDatabase.ImportAsset(Destination, ImportAssetOptions.ForceSynchronousImport);
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.OpenScene(Destination, OpenSceneMode.Additive);
        SceneManager.SetActiveScene(scene);
        try
        {
            var game = Components<GameManager>(scene).Single();
            var camera = Components<Camera>(scene).Single(item => item.CompareTag("MainCamera"));
            RemoveOldStages(scene);
            SetupImageStageLighting(game);
            SetupCamera(game, camera);
            BuildBackdrop(scene, game, camera);
            RenderSettings.fog = false;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.52f, .56f, .65f);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new IOException("Cannot save the new image battle scene.");
            RegisterScene();
            RouteLoadingScene();
            Validate(scene);
        }
        finally
        {
            if (previous.IsValid() && previous.isLoaded)
                SceneManager.SetActiveScene(previous);
            EditorSceneManager.CloseScene(scene, true);
        }
        bool dirty = Enumerable.Range(0, SceneManager.sceneCount)
            .Any(index => SceneManager.GetSceneAt(index).isDirty);
        if (!dirty)
            EditorSceneManager.OpenScene(Destination, OpenSceneMode.Single);
        AssetDatabase.Refresh();
        Debug.Log("Created BattleImageScene with the original combat, UI, audio and VFX bindings.");
    }

    static T[] Components<T>(Scene scene) where T : Component
    {
        return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();
    }

    static void RemoveOldStages(Scene scene)
    {
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "BOM Meme Plaza" || root.name.StartsWith("Environment") ||
                root.name.StartsWith("MemeColosseum_Stage") || root.GetComponent<MemeArena.MemeArenaStage>() ||
                root.name == "Checker room and luminous panels" || root.name == "Combo floor extension")
                Object.DestroyImmediate(root);
        }
    }

    static void SetupCamera(GameManager game, Camera camera)
    {
        var legacy = camera.GetComponent<MortalKombatCamera>();
        if (legacy)
            legacy.enabled = false;
        var director = camera.GetComponent<FrankCinematicCamera>();
        director.enabled = true;
        director.battle = game;
        director.fixedBattleView = true;
        director.fixedViewEuler = new Vector3(6f, 180f, 0f);
        director.fixedFocusOffset = new Vector3(0f, 1.8f, 0f);
        director.fixedViewDistance = 6.8f;
        director.fixedFieldOfView = 42f;
        director.fixedFollowSeconds = .16f;
        director.viewportMargin = .08f;
        var shake = camera.GetComponent<BattleCameraShake>();
        if (shake)
        {
            shake.motionScale = 0f;
            shake.rollDegrees = 0f;
            shake.enabled = false;
        }
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(.32f, .61f, .9f);
        camera.nearClipPlane = .03f;
        camera.farClipPlane = 100f;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = false;
        director.ResetView();
        director.Apply(0f, true);
    }

    static void BuildBackdrop(Scene scene, GameManager game, Camera camera)
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.textureType = TextureImporterType.Default;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.mipmapEnabled = false;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.maxTextureSize = 2048;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath);
        if (!texture)
            throw new InvalidOperationException("The supplied stage image cannot be loaded.");
        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        AssetDatabase.Refresh();
        var material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        material.name = "Floating island stage image";
        material.SetTexture("_BaseMap", texture);
        material.SetColor("_BaseColor", Color.white);
        AssetDatabase.CreateAsset(material, MaterialPath);
        var root = new GameObject("Battle Image Stage");
        SceneManager.MoveGameObjectToScene(root, scene);
        var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "Single arena image";
        quad.transform.SetParent(root.transform, false);
        Object.DestroyImmediate(quad.GetComponent<Collider>());
        var renderer = quad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        Vector3 ground = (game.leftCombat.transform.position + game.rightCombat.transform.position) * .5f;
        var floor = new GameObject("Invisible combat floor");
        floor.transform.SetParent(root.transform, false);
        floor.transform.position = ground - Vector3.up * .1f;
        floor.AddComponent<BoxCollider>().size = new Vector3(200f, .2f, 20f);
        var backdrop = root.AddComponent<BattleImageBackdrop>();
        backdrop.battleCamera = camera;
        backdrop.image = quad.transform;
        backdrop.texture = texture;
        backdrop.groundAnchor = ground;
        backdrop.RefreshBackdrop();
        AddInvisibleShadowFloor(backdrop);
    }

    static void RegisterScene()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(item => item.path == Destination))
            scenes.Add(new EditorBuildSettingsScene(Destination, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static void RouteLoadingScene(string targetScene = "BattleImageScene")
    {
        const string path = "Assets/Scenes/LoadingScene.unity";
        var loaded = SceneManager.GetSceneByPath(path);
        if (loaded.IsValid() && loaded.isLoaded && loaded.isDirty)
            throw new InvalidOperationException("LoadingScene has unsaved changes; routing was not changed.");
        bool alreadyLoaded = loaded.IsValid() && loaded.isLoaded;
        var scene = alreadyLoaded ? loaded : EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            Components<LoaddingManager>(scene).Single().targetSceneName = targetScene;
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException("Cannot save the loading destination.");
        }
        finally
        {
            if (!alreadyLoaded)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    public static void FinishSetup()
    {
        RouteLoadingScene();
        var scene = SceneManager.GetSceneByPath(Destination);
        if (!scene.IsValid() || !scene.isLoaded)
            scene = EditorSceneManager.OpenScene(Destination, OpenSceneMode.Additive);
        RemoveOldStages(scene);
        SetupImageStageLighting(Components<GameManager>(scene).Single());
        AddInvisibleShadowFloor(Components<BattleImageBackdrop>(scene).Single());
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene))
            throw new IOException("Cannot save the image stage cleanup.");
        Validate(scene);
        Require(!Enumerable.Range(0, SceneManager.sceneCount)
            .Any(index => SceneManager.GetSceneAt(index).isDirty), "Keep unsaved scenes open before switching scenes.");
        EditorSceneManager.OpenScene(Destination, OpenSceneMode.Single);
    }
}
