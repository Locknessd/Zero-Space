using System;
using UnityEngine;
using UnityEngine.Rendering;

[DefaultExecutionOrder(-31000)]
[DisallowMultipleComponent]
public sealed class BattleArenaSelector : MonoBehaviour
{
    public enum Venue { Tideworks, Meridian, CinderGate, Moonveil, BonkBureau }
    [Tooltip("Opening venue. F6 cycles venues in Play Mode. The player also accepts -battleArena <name>.")]
    public Venue openingVenue = Venue.Meridian;
    public GameObject tideworks;
    public BattleLightingRig rig;
    public Venue Current { get; private set; }
    BattleVenue installed;
    BattleVenue.Lighting original;
    LightProbes originalProbes;
    LightmapData[] originalMaps;
    DefaultReflectionMode originalMode;
    Texture originalReflection;

    void Awake()
    {
        original = new BattleVenue.Lighting
        {
            sky = RenderSettings.skybox, fogDensity = RenderSettings.fogDensity, haze = RenderSettings.fogColor,
            zenith = RenderSettings.ambientSkyColor, horizon = RenderSettings.ambientEquatorColor,
            ground = RenderSettings.ambientGroundColor, sunRotation = rig.key.transform.rotation,
            sun = rig.key.color, fill = rig.fill.color, rim = rig.rim.color,
            sunStrength = rig.key.intensity, fillStrength = rig.fill.intensity, rimStrength = rig.rim.intensity
        };
        originalProbes = LightmapSettings.lightProbes;
        originalMaps = LightmapSettings.lightmaps;
        originalMode = RenderSettings.defaultReflectionMode;
        originalReflection = RenderSettings.customReflectionTexture;
        var selected = openingVenue;
        var args = Environment.GetCommandLineArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "-battleArena" && Enum.TryParse(args[i + 1], true, out Venue option) && Enum.IsDefined(typeof(Venue), option))
                selected = option;
        Select(selected);
    }

    static readonly int VenueCount = Enum.GetValues(typeof(Venue)).Length;

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.F6))
            Select((Venue)(((int)Current + 1) % VenueCount));
    }

    public bool Select(Venue next)
    {
        if (Current == next) return true;
        BattleVenue replacement = null;
        if (next != Venue.Tideworks)
        {
            var prefab = Resources.Load<BattleVenue>("BattleVenues/" + next);
            if (!prefab) { Debug.LogError("Missing battle venue " + next, this); return false; }
            replacement = Instantiate(prefab, Vector3.zero, Quaternion.identity);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(replacement.gameObject, gameObject.scene);
        }
        if (installed) { installed.gameObject.SetActive(false); Destroy(installed.gameObject); }
        installed = replacement;
        tideworks.SetActive(!installed);
        if (installed) installed.ApplyBakedLighting(originalMaps);
        else
        {
            LightmapSettings.lightmaps = originalMaps;
            LightmapSettings.lightProbes = originalProbes;
            RenderSettings.defaultReflectionMode = originalMode;
            RenderSettings.customReflectionTexture = originalReflection;
        }
        var look = installed ? installed.lighting : original;
        RenderSettings.skybox = look.sky;
        RenderSettings.fogColor = look.haze; RenderSettings.fogDensity = look.fogDensity;
        RenderSettings.ambientSkyColor = look.zenith; RenderSettings.ambientEquatorColor = look.horizon;
        RenderSettings.ambientGroundColor = look.ground;
        rig.key.transform.rotation = look.sunRotation;
        rig.key.color = look.sun; rig.fill.color = look.fill; rig.rim.color = look.rim;
        rig.SetVenueIntensities(look.sunStrength, look.fillStrength, look.rimStrength);
        Current = next;
        return true;
    }
}
