using System;
using System.Collections.Generic;
using FrankRetarget;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Short world-space ribbons sampled from the actual animated weapon mesh.</summary>
[DisallowMultipleComponent]
public sealed partial class BattleWeaponTrails : MonoBehaviour
{
    [Serializable]
    public sealed class Style
    {
        public TrumpWeaponManager.WeaponType weapon;
        public Color color = new Color(1, .72f, .15f, .8f);
        [Range(.04f, .2f)] public float lifetime = .1f;
        [Range(0, .95f)] public float bladeStart = .2f;
        [Range(0, .95f)] public float thrustBladeStart = .9f;
        [Range(0, .2f)] public float thrustWidth;
        [Range(.025f, .2f)] public float followThroughSeconds = .025f;
        public Material material;
    }

    public Material material;
    public Style[] styles = Array.Empty<Style>();
    [Serializable]
    public sealed class StaticBlade
    {
        public Mesh mesh;
        public Vector3 bladeBase, bladeTip;
        public BonePoint[] baseBones = Array.Empty<BonePoint>();
        public BonePoint[] tipBones = Array.Empty<BonePoint>();
    }
    [Serializable]
    public sealed class BonePoint
    {
        public int bone;
        public Vector3 point;
        public float weight;
    }
    [Tooltip("Calibrated blade endpoints use only a few bone transforms, including meshes without Read/Write.")]
    public StaticBlade[] staticBlades = Array.Empty<StaticBlade>();
    [Tooltip("Exact mesh identities excluded from weapon trails and native blade effect selection.")]
    public Mesh[] excludedMeshes = Array.Empty<Mesh>();
    [Range(8, 32)] public int maxTrails = 16;
    [Tooltip("Clear cached world ribbons if a fighter root jumps this far in one update, in metres.")]
    [Min(.25f)] public float discontinuityDistance = 2.5f;
    public int ActiveTrailCount
    {
        get
        {
            int count = 0;
            foreach (var trail in pool) if (trail.root && trail.root.activeSelf) count++;
            return count;
        }
    }
    public int PooledTrailCount => pool.Count;
    public int SampledPoseCount { get; private set; }
    // Cosmetic sampling never evaluates an entire future swing in one frame.
    public const int MaximumPoseSamplesPerCall = 12;
    public int MaximumObservedSampleBatch { get; private set; }

    sealed class Window
    {
        public BattleSfxBank.Cue cue;
        public float start, end;
        public bool shield;
    }
    sealed class Strip
    {
        public Mesh mesh;
        public MeshRenderer meshRenderer;
        public Renderer source;
        public readonly List<Vector3> inner = new List<Vector3>(98);
        public readonly List<Vector3> tip = new List<Vector3>(98);
        public int baseIndex, tipIndex;
        public Vector3 thrustAxis;
        public Vector3 thrustDirection;
    }
    sealed class Trail
    {
        public GameObject root;
        public readonly List<Strip> strips = new List<Strip>();
        public Window window;
        public Style style;
        public float sampleStep, clock;
        public int sampleSteps, sampleOffset;
    }

    readonly List<Window> windows = new List<Window>();
    readonly List<Trail> pool = new List<Trail>();
    readonly List<Vector3> geometry = new List<Vector3>();
    readonly List<Vector3> vertices = new List<Vector3>(200);
    readonly List<Color> colors = new List<Color>(200);
    readonly List<Vector2> uvs = new List<Vector2>(200);
    readonly List<int> triangles = new List<int>(600);
    readonly List<Renderer> candidates = new List<Renderer>();
    readonly Dictionary<Renderer, Vector3> before = new Dictionary<Renderer, Vector3>();
    readonly Dictionary<SkinnedMeshRenderer, Transform[]> boneCache = new Dictionary<SkinnedMeshRenderer, Transform[]>();
    readonly Dictionary<Mesh, StaticBlade> calibrationCache = new Dictionary<Mesh, StaticBlade>();
    readonly HashSet<BattleSfxBank.Cue> assignedHits = new HashSet<BattleSfxBank.Cue>();
    FrankBattlePairPlayback owner;
    CharacterCombat attacker;
    Style style;
    Camera view;
    Material directedMaterial;
    readonly List<Material> finishSlots = new List<Material>(2);
    MaterialPropertyBlock edgeProperties;
    static readonly int Inlay = Shader.PropertyToID("_Inlay");
    Mesh scratch;
    Transform poolRoot;
    Vector3 lastRootPosition;
    int playbackId = -1;

    public bool Owns(GameObject root) => root && pool.Exists(t => t.root == root);

    public void Begin(FrankBattlePairPlayback playback, CharacterCombat source, BattleSfxBank.Move profile, Camera camera = null, Material cinematicMaterial = null)
    {
        Clear();
        if (!playback || !source || profile?.cues == null) return;
        owner = playback;
        attacker = source;
        view = camera;
        directedMaterial = cinematicMaterial;
        playbackId = playback.PlaybackId;
        lastRootPosition = source.transform.position;
        style = Array.Find(styles ?? Array.Empty<Style>(), s => s != null && s.weapon == playback.Move.weapon);
        windows.Clear(); assignedHits.Clear();
        if (!isActiveAndEnabled || !material || style == null || playback.Move.skill != BattleSkill.None ||
            playback.Move.weapon == TrumpWeaponManager.WeaponType.None) return;
        foreach (var cue in profile.cues)
        {
            if (cue.group == null || !cue.group.EndsWith("swing", StringComparison.Ordinal)) continue;
            BattleSfxBank.Cue hit = null;
            foreach (var candidate in profile.cues)
                if (candidate.seconds > cue.seconds && candidate.seconds - cue.seconds <= .65f &&
                    (candidate.group == "light_hit" || candidate.group == "heavy_hit" || candidate.group == "stab_hit") &&
                    !assignedHits.Contains(candidate)) { hit = candidate; break; }
            bool weaponHit = hit != null && (hit.contactSource == "Weapon" || hit.contactSource == "Shield");
            bool weaponSwing = hit == null && cue.group != "light_swing" &&
                (string.IsNullOrEmpty(cue.contactSource) || cue.contactSource == "Weapon" ||
                    cue.contactSource == "Shield");
            if (!weaponHit && !weaponSwing)
                continue;
            if (hit != null)
                assignedHits.Add(hit);
            // A withdrawal or feint still sweeps the actual blade without adding a damage contact.
            float strikeTime = hit != null ? hit.seconds : cue.seconds + style.lifetime;
            float end = Mathf.Min(playback.Duration, strikeTime + style.followThroughSeconds);
            // A rapid combo needs the return motion too, but each new stroke owns
            // its own sweep rather than extending the preceding ribbon into it.
            foreach (var next in profile.cues)
                if (next.seconds > (hit != null ? hit.seconds : cue.seconds) && next.group != null &&
                    next.group.EndsWith("swing", StringComparison.Ordinal))
                { end = Mathf.Min(end, next.seconds); break; }
            windows.Add(new Window { cue = cue, shield = (hit?.contactSource ?? cue.contactSource) == "Shield",
                start = Mathf.Max(0, cue.seconds - 1f / 30f),
                end = end });
        }
    }

    static bool IsShield(Renderer r) => r.name.IndexOf("shield", StringComparison.OrdinalIgnoreCase) >= 0;
    static Vector3 WidenThrust(Vector3 inner, Vector3 tip, Vector3 axis, float width)
    {
        float projected = Vector3.Dot(inner - tip, axis);
        if (Mathf.Abs(projected) >= width) return inner;
        return inner + axis * ((projected < 0 ? -width : width) - projected);
    }
    bool Usable(Renderer r) => r && r.enabled && r.gameObject.activeInHierarchy &&
        r.name.IndexOf("gun", StringComparison.OrdinalIgnoreCase) < 0 &&
        IsRendererMeshEligible(r) && r.name.IndexOf("case", StringComparison.OrdinalIgnoreCase) < 0;

    /// <summary>Allocation-free identity filter; a missing mesh or configuration preserves legacy eligibility.</summary>
    public bool IsMeshEligible(Mesh mesh)
    {
        if (!mesh || excludedMeshes == null)
            return true;
        for (int index = 0; index < excludedMeshes.Length; index++)
            if (excludedMeshes[index] && excludedMeshes[index] == mesh)
                return false;
        return true;
    }

    /// <summary>Checks static and skinned shared meshes without reading geometry or allocating names.</summary>
    public bool IsRendererMeshEligible(Renderer renderer)
    {
        if (!renderer)
            return false;
        if (excludedMeshes == null || excludedMeshes.Length == 0)
            return true;
        if (renderer is SkinnedMeshRenderer skin)
            return IsMeshEligible(skin.sharedMesh);
        return !renderer.TryGetComponent<MeshFilter>(out var filter) || IsMeshEligible(filter.sharedMesh);
    }

    public void End(FrankBattlePairPlayback playback)
    {
        if (owner != playback) return;
        owner = null; attacker = null;
    }

    void LateUpdate()
    {
        if (owner && owner.Playing) return;
        foreach (var trail in pool)
            if (trail.root && trail.root.activeSelf)
            {
                trail.clock += Time.deltaTime;
                if (trail.clock > trail.window.end + trail.style.lifetime) trail.root.SetActive(false);
                else Draw(trail, trail.clock);
            }
    }

    public void Clear()
    {
        foreach (var trail in pool)
        {
            if (trail.root) trail.root.SetActive(false);
            foreach (var strip in trail.strips)
            {
                strip.inner.Clear();
                strip.tip.Clear();
                strip.source = null;
                strip.mesh.Clear();
            }
        }
        playbackId = -1;
        boneCache.Clear();
        owner = null; attacker = null;
    }
    void OnDisable() => Clear();
    void OnDestroy()
    {
        foreach (var trail in pool) foreach (var strip in trail.strips) Dispose(strip.mesh);
        Dispose(scratch);
        if (poolRoot) Dispose(poolRoot.gameObject);
    }
    static void Dispose(UnityEngine.Object item)
    {
        if (!item) return;
        if (Application.isPlaying) Destroy(item); else DestroyImmediate(item);
    }
}
