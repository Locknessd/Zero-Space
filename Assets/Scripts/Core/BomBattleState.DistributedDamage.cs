using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

public sealed partial class BomBattleState
{
    private sealed class DistributedAction
    {
        public string Target;
        public BomDamagePlan Plan;
        public int Presented, Confirmed;
        public bool Redistributing = true;
    }

    private readonly Dictionary<string, DistributedAction> distributed = new Dictionary<string, DistributedAction>();
    private readonly List<string> distributedOrder = new List<string>();
    private const int MaxDistributedActions = 64;

    public void BeginDistributedAction(string actionId, string target, BomDamagePlan plan)
    {
        if (string.IsNullOrEmpty(actionId) || Side(target) == null || plan == null)
            throw new ArgumentException("Distributed action needs an ID, target and damage plan.");
        if (distributed.ContainsKey(actionId)) return;
        if (distributedOrder.Count >= MaxDistributedActions)
        {
            distributed.Remove(distributedOrder[0]);
            distributedOrder.RemoveAt(0);
        }
        predictions.RemoveAll(p => p.Action == actionId);
        distributed.Add(actionId, new DistributedAction { Target = target, Plan = plan });
        distributedOrder.Add(actionId);
    }

    public void PresentDistributedHit(string actionId, int visualIndex)
    {
        if (actionId == null || !distributed.TryGetValue(actionId, out var action) ||
            !action.Redistributing) return;
        action.Presented = Math.Max(action.Presented, Math.Min(visualIndex, action.Plan.VisualHitCount));
        CompleteDistributedAction(action);
    }

    public void EndDistributedAction(string actionId)
    {
        if (actionId == null || !distributed.TryGetValue(actionId, out var action)) return;
        // On timeout/interruption expose the latest authoritative bars and accept subsequent server deltas.
        // A fully shown action keeps its offset until the final server acknowledgement arrives.
        if (action.Presented < action.Plan.VisualHitCount) action.Redistributing = false;
    }

    private bool ConfirmDistributedHit(JObject payload)
    {
        string id = payload.Value<string>("actionId");
        if (id == null || !distributed.TryGetValue(id, out var action)) return false;
        int hit = payload.Value<int>("hitIndex");
        if (payload.Value<string>("target") != action.Target || hit <= action.Confirmed ||
            hit > action.Plan.ServerHitCount) return true;
        action.Confirmed = hit;
        SetBars(action.Target, payload);
        CompleteDistributedAction(action);
        return true;
    }

    private static void CompleteDistributedAction(DistributedAction action)
    {
        if (action.Presented == action.Plan.VisualHitCount && action.Confirmed == action.Plan.ServerHitCount)
            action.Redistributing = false;
    }

    private void ApplyDistributedOffsets(string target, ref decimal hp, ref decimal block)
    {
        foreach (var action in distributed.Values)
        {
            if (!action.Redistributing || action.Target != target) continue;
            // Authoritative bars already include published BE damage. Replace that portion with the
            // amount actually shown by the animation; heals, shield grants and DOT remain immediate.
            hp += (decimal)action.Plan.ServerHp(action.Confirmed) - action.Plan.PresentedHp(action.Presented);
            block += (decimal)action.Plan.ServerBlock(action.Confirmed) - action.Plan.PresentedBlock(action.Presented);
        }
    }

    private void ClearDistributedActions()
    {
        distributed.Clear();
        distributedOrder.Clear();
    }
}
