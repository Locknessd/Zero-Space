using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>Three status slots and one independent heal instance per fighter; server-owned lifetime.</summary>
public sealed class BomStatusVfx : MonoBehaviour
{
    public const int MaximumStatuses = 3;
    private sealed class FighterEffects
    {
        public readonly BomCartoonEffect[] Slots = new BomCartoonEffect[MaximumStatuses];
        public readonly Dictionary<string, BomCartoonEffect> Cached = new Dictionary<string, BomCartoonEffect>();
        public BomCartoonEffect Heal;
        public BomCartoonEffect Ready;
    }

    private readonly FighterEffects[] fighters = { new FighterEffects(), new FighterEffects() };
    private readonly List<string> selected = new List<string>(MaximumStatuses);
    private readonly List<int> selectedTurns = new List<int>(MaximumStatuses);
    private GameManager game;
    private BomStatusVfxCatalog catalog;
    private Transform pool;
    private Camera cameraSource;

    public int ActiveStatusCount(string side)
    {
        var fighter = For(side);
        int count = 0;
        if (fighter != null) foreach (var effect in fighter.Slots) if (effect?.Active == true) count++;
        return count;
    }

    public GameObject HealingInstance(string side) => For(side)?.Heal?.Root;

    public void Initialize(GameManager manager)
    {
        if (pool) return;
        game = manager;
        catalog = Resources.Load<BomStatusVfxCatalog>("Bom/StatusVfxCatalog");
        if (!catalog)
        {
            Debug.LogError("[BOM VFX] Missing Resources/Bom/StatusVfxCatalog. Run Install Cartoon Status VFX.");
            return;
        }
        pool = new GameObject("BOM status VFX pool").transform;
        pool.SetParent(transform, false);
        foreach (var root in game.gameObject.scene.GetRootGameObjects())
            foreach (var camera in root.GetComponentsInChildren<Camera>(true))
                if (camera.CompareTag("MainCamera")) cameraSource = camera;
        // Allocate the finite catalog while the scene initializes, before hit callbacks.
        // All cached roots stay inactive; only the existing three slots are rendered.
        foreach (var fighter in fighters)
        {
            if (!game.BomUsesRageRules)
                foreach (var entry in catalog.statuses)
                    if (entry != null && entry.prefab && !string.IsNullOrEmpty(entry.kind))
                        GetStatus(fighter, entry);
            if (catalog.healing?.prefab) fighter.Heal = new BomCartoonEffect(pool, catalog.healing, true);
            var ready = catalog.Find("CRIT");
            if (ready?.prefab) fighter.Ready = new BomCartoonEffect(pool, ready, false);
        }
    }

    public void SyncRage(string side, bool ready, string condition)
    {
        var fighter = For(side);
        if (fighter == null) return;
        foreach (var effect in fighter.Slots) effect?.Stop();
        bool show = ready && condition != "KO" && condition != "DYING";
        if (show && fighter.Ready?.Active == false) fighter.Ready.Restart();
        if (!show) fighter.Ready?.Stop();
        if (condition == "KO") fighter.Heal?.Stop();
        Tick();
    }

    public bool UltimateAuraActive(string side) => For(side)?.Ready?.Active == true;

    public void Sync(string side, JObject status, int turn, string condition)
    {
        var fighter = For(side);
        if (fighter == null || !pool || !catalog) return;
        selected.Clear();
        selectedTurns.Clear();
        if (condition != "KO")
        {
            // Newest fromTurn wins; equal turns use the later server-array entry as a stable tie-break.
            if (status?["effects"] is JArray effects)
                foreach (var effect in effects)
                {
                    string kind = effect.Value<string>("kind");
                    int from = effect.Value<int?>("fromTurn") ?? turn;
                    if (turn < from ||
                        turn > (effect.Value<int?>("untilTurn") ?? turn) || catalog.Find(kind) == null) continue;
                    int previous = selected.IndexOf(kind);
                    if (previous >= 0)
                    {
                        if (selectedTurns[previous] > from) continue;
                        selected.RemoveAt(previous);
                        selectedTurns.RemoveAt(previous);
                    }
                    int position = 0;
                    while (position < selectedTurns.Count && selectedTurns[position] <= from) position++;
                    selected.Insert(position, kind);
                    selectedTurns.Insert(position, from);
                    if (selected.Count > MaximumStatuses)
                    {
                        selected.RemoveAt(0);
                        selectedTurns.RemoveAt(0);
                    }
                }
        }
        foreach (var instance in fighter.Slots)
            if (instance != null && !selected.Contains(instance.Entry.kind)) instance.Stop();
        foreach (string kind in selected)
        {
            int existing = -1;
            for (int i = 0; i < MaximumStatuses; i++)
                if (fighter.Slots[i]?.Entry.kind == kind) { existing = i; break; }
            if (existing >= 0)
            {
                if (!fighter.Slots[existing].Active) fighter.Slots[existing].Restart();
                continue;
            }
            for (int i = 0; i < MaximumStatuses; i++)
            {
                if (fighter.Slots[i]?.Active == true) continue;
                fighter.Slots[i]?.Stop();
                var entry = catalog.Find(kind);
                if (!entry.prefab) break;
                // Keep inactive catalog effects for subsequent turns/matches instead
                // of destroying and recreating their particle hierarchies on a hit.
                fighter.Slots[i] = GetStatus(fighter, entry);
                fighter.Slots[i].Restart();
                break;
            }
        }
        if (condition == "KO") fighter.Heal?.Stop();
        Tick();
    }

    public void PlayHealing(string side)
    {
        var fighter = For(side);
        if (fighter == null || !pool || !catalog || catalog.healing?.prefab == null) return;
        if (fighter.Heal == null) fighter.Heal = new BomCartoonEffect(pool, catalog.healing, true);
        fighter.Heal.Restart(catalog.healSeconds);
        Tick();
    }

    private FighterEffects For(string side) => side == "A" ? fighters[0] : side == "B" ? fighters[1] : null;

    private BomCartoonEffect GetStatus(FighterEffects fighter, BomStatusVfxCatalog.Entry entry)
    {
        if (fighter.Cached.TryGetValue(entry.kind, out var cached)) return cached;
        cached = new BomCartoonEffect(pool, entry, false);
        fighter.Cached.Add(entry.kind, cached);
        return cached;
    }

    private void LateUpdate() => Tick();

    private void Tick()
    {
        if (!game || !pool) return;
        if (!cameraSource) cameraSource = Camera.main;
        for (int i = 0; i < fighters.Length; i++)
        {
            var character = i == 0 ? game.leftCombat : game.rightCombat;
            if (!character || !character.Animator) continue;
            var anchor = character.Animator.transform;
            var feet = anchor.position;
            float height = 2;
            var animator = character.Animator;
            if (animator.isHuman)
            {
                // Retargeted source-pair motions update these target bones too.
                var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips) feet = new Vector3(hips.position.x, feet.y, hips.position.z);
                var head = animator.GetBoneTransform(HumanBodyBones.Head);
                if (head) height = Mathf.Clamp(head.position.y - feet.y + .25f, .8f, 4);
            }
            for (int slot = 0; slot < MaximumStatuses; slot++)
                fighters[i].Slots[slot]?.Tick(feet, height, slot, cameraSource);
            fighters[i].Heal?.Tick(feet, height, 0, cameraSource);
            fighters[i].Ready?.Tick(feet, height, 1, cameraSource);
        }
    }

    public void Clear()
    {
        foreach (var fighter in fighters)
        {
            foreach (var effect in fighter.Slots) effect?.Stop();
            fighter.Heal?.Stop();
            fighter.Ready?.Stop();
        }
    }

    private void OnDisable() => Clear();

    private void OnDestroy()
    {
        foreach (var fighter in fighters)
        {
            foreach (var effect in fighter.Cached.Values) effect.Dispose();
            fighter.Cached.Clear();
            fighter.Heal?.Dispose();
            fighter.Ready?.Dispose();
        }
        if (!pool) return;
        if (Application.isPlaying) Destroy(pool.gameObject);
        else DestroyImmediate(pool.gameObject);
    }
}
