using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class BattleImageSceneSetup
{
    static void SetupImageStageLighting(GameManager game)
    {
        var rig = game.GetComponent<BattleLightingRig>();
        if (!rig || !rig.key)
            throw new InvalidOperationException("The original battle light rig is missing.");
        rig.key.gameObject.SetActive(true);
        rig.key.enabled = true;
        rig.key.type = LightType.Directional;
        rig.key.lightmapBakeType = LightmapBakeType.Realtime;
        rig.key.color = new Color(1f, .92f, .82f);
        rig.key.intensity = 1.35f;
        rig.key.transform.rotation = Quaternion.Euler(38f, 150f, 0f);
        rig.key.shadows = LightShadows.Soft;
        rig.key.shadowStrength = .85f;
        rig.key.shadowBias = .025f;
        rig.key.shadowNormalBias = .08f;
        if (rig.fill)
        {
            rig.fill.color = new Color(.72f, .83f, 1f);
            rig.fill.intensity = .5f;
        }
        if (rig.rim)
            rig.rim.intensity = .65f;
    }

    static void AddInvisibleShadowFloor(BattleImageBackdrop stage)
    {
        const string path = "Assets/Rendering/BattleImageStage/FloorShadows.mat";
        const string shaderPath = "Assets/Rendering/BattleImageStage/ImageStageShadows.shader";
        Transform floor = stage.transform.Find("Invisible combat floor");
        if (!floor || floor.Find("Character shadows"))
            return;
        AssetDatabase.ImportAsset(shaderPath, ImportAssetOptions.ForceSynchronousImport);
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
        if (!shader || ShaderUtil.ShaderHasError(shader))
            throw new InvalidOperationException("The transparent floor shadow shader cannot be compiled.");
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(shader);
            material.name = "Invisible floor - character shadows only";
            AssetDatabase.CreateAsset(material, path);
        }
        var surface = GameObject.CreatePrimitive(PrimitiveType.Plane);
        surface.name = "Character shadows";
        surface.transform.SetParent(floor, false);
        surface.transform.localPosition = Vector3.up * .085f;
        surface.transform.localScale = new Vector3(20f, 1f, 2f);
        UnityEngine.Object.DestroyImmediate(surface.GetComponent<Collider>());
        var renderer = surface.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        AssetDatabase.SaveAssets();
    }
}
