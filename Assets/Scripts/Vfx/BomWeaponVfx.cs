using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Bounded world-space geometry/particle pool. All effects are cosmetic and use real hit callbacks.</summary>
public sealed partial class BomWeaponVfx : MonoBehaviour
{
    private sealed class Stroke
    {
        public LineRenderer Line;
        public float Age, Life, Width;
        public Color Color;
        public Transform Follow;
        public Vector3 Origin;
        public Vector3 Velocity;
    }
    private readonly List<Stroke> strokes = new List<Stroke>();
    private readonly List<ParticleSystem> particles = new List<ParticleSystem>();
    private Material material;
    private CharacterCombat attacker, defender;
    private BomWeaponId weapon;
    private JObject action;
    private Transform root;
    public int ActiveStrokeCount { get; private set; }
    public int PoolSize => strokes.Count + particles.Count;
    public int ContactCount { get; private set; }
    public BomWeaponId CurrentWeapon => weapon;
    private const int MaxStrokes = 72;
    private const int MaxParticles = 12;

    private void Awake()
    {
        if (material) return;
        var shader = Resources.Load<Shader>("Bom/BomVfx");
        if (!shader) { Debug.LogError("[BOM VFX] Missing Resources/Bom/BomVfx shader."); return; }
        material = new Material(shader) { name = "BOM runtime VFX" };
        root = new GameObject("BOM weapon VFX pool").transform;
        root.SetParent(transform, false);
    }

    public void Begin(JObject command, BomWeaponId id, CombatTripletData move,
        CharacterCombat source, CharacterCombat target)
    {
        action = command;
        weapon = id;
        attacker = source;
        defender = target;
        ContactCount = 0;
        if (command.Value<string>("kind") == "ULTIMATE")
            Ring(Body(source), Color.yellow, .7f, .08f, .5f);
    }

    public void Contact(JObject hit)
    {
        if (action == null || !attacker || !defender || hit.Value<bool?>("miss") == true) return;
        ContactCount++;
        Vector3 point = Body(defender);
        var native = attacker.SourcePlayback?.ReceiverActor;
        if (native && native.Pose && native.Pose.targetHips) point = native.Pose.targetHips.position + Vector3.up * .3f;
        float direction = Mathf.Sign(defender.transform.position.x - attacker.transform.position.x);
        WeaponImpact(weapon, point, direction);
    }

    public void StopAction()
    {
        action = null;
        attacker = defender = null;
    }

    public void Clear()
    {
        StopAction();
        foreach (var stroke in strokes) if (stroke.Line) stroke.Line.gameObject.SetActive(false);
        foreach (var system in particles)
            if (system) system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private static Vector3 Body(CharacterCombat fighter)
    {
        if (fighter.Animator && fighter.Animator.isHuman)
        {
            var hips = fighter.Animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips) return hips.position + Vector3.up * .3f;
        }
        return fighter.transform.position + Vector3.up;
    }

    private void StrokePath(Vector3[] points, Color color, float width = .035f, float life = .3f,
        Transform follow = null, Vector3 velocity = default)
    {
        if (!material || !root) return;
        var stroke = strokes.Find(s => !s.Line.gameObject.activeSelf);
        if (stroke == null)
        {
            if (strokes.Count >= MaxStrokes) return;
            var go = new GameObject("VFX stroke", typeof(LineRenderer));
            go.transform.SetParent(root, false);
            stroke = new Stroke { Line = go.GetComponent<LineRenderer>() };
            var line = stroke.Line;
            line.sharedMaterial = material;
            line.useWorldSpace = false;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            line.numCornerVertices = 2;
            strokes.Add(stroke);
        }
        var renderer = stroke.Line;
        renderer.transform.localPosition = Vector3.zero;
        renderer.transform.localRotation = Quaternion.identity;
        renderer.transform.localScale = Vector3.one;
        renderer.positionCount = points.Length;
        // Store world coordinates relative to the pooled object's parent, not the moving fighter root.
        for (int i = 0; i < points.Length; i++) renderer.SetPosition(i, root.InverseTransformPoint(points[i]));
        renderer.widthMultiplier = width;
        renderer.startColor = renderer.endColor = color;
        stroke.Age = 0;
        stroke.Life = life;
        stroke.Width = width;
        stroke.Color = color;
        stroke.Follow = follow;
        stroke.Origin = follow ? follow.position : Vector3.zero;
        stroke.Velocity = velocity;
        renderer.gameObject.SetActive(true);
    }

    private void Burst(Vector3 position, Color color, int count = 16, float speed = 1.5f, float size = .07f)
    {
        if (!material || !root) return;
        var system = particles.Find(p => !p.IsAlive(true));
        if (!system)
        {
            if (particles.Count >= MaxParticles) return;
            var go = new GameObject("VFX burst", typeof(ParticleSystem));
            go.transform.SetParent(root, false);
            system = go.GetComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission = system.emission;
            emission.enabled = false;
            var main = system.main;
            main.loop = false;
            main.playOnAwake = false;
            main.maxParticles = 96;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = .08f;
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
            particles.Add(system);
        }
        system.transform.position = position;
        var settings = system.main;
        settings.startColor = color;
        settings.startSize = size;
        settings.startSpeed = speed;
        settings.startLifetime = .35f;
        settings.gravityModifier = .3f;
        system.Play();
        system.Emit(count);
    }

    private void LateUpdate()
    {
        ActiveStrokeCount = 0;
        foreach (var stroke in strokes)
        {
            if (!stroke.Line || !stroke.Line.gameObject.activeSelf) continue;
            stroke.Age += Time.deltaTime;
            if (stroke.Age >= stroke.Life) { stroke.Line.gameObject.SetActive(false); continue; }
            ActiveStrokeCount++;
            float fade = 1 - stroke.Age / stroke.Life;
            Color color = stroke.Color;
            color.a *= fade;
            stroke.Line.startColor = stroke.Line.endColor = color;
            stroke.Line.widthMultiplier = stroke.Width * (.4f + .6f * fade);
            Vector3 offset = stroke.Velocity * stroke.Age;
            if (stroke.Follow) offset += stroke.Follow.position - stroke.Origin;
            stroke.Line.transform.localPosition = root.InverseTransformVector(offset);
        }
    }

    private void OnDisable() => Clear();
    private void OnDestroy()
    {
        if (root) DestroyOwned(root.gameObject);
        if (material) DestroyOwned(material);
    }

    private static void DestroyOwned(Object owned)
    {
        if (Application.isPlaying) Destroy(owned);
        else DestroyImmediate(owned);
    }
}
