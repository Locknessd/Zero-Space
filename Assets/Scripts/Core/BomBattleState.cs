using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

/// <summary>Presentation values only. All damage, turns, effects and outcomes originate on the server.</summary>
public sealed partial class BomBattleState
{
    public sealed class Fighter
    {
        public long Hp, Block;
        public long Energy, Threshold;
        public long Charges, ChargeDamage;
        public bool UltimateReady;
        public int Level = 1, Rescues = 3;
        public JObject Status = new JObject();
        public string Condition = "";
    }

    private sealed class Prediction
    {
        public string Action, Side;
        public int Hit;
        public long Hp, Block;
    }

    public readonly Fighter A = new Fighter();
    public readonly Fighter B = new Fighter();
    public string MatchId { get; private set; }
    public long MaxHp { get; private set; }
    public string Rules { get; private set; } = "SLOTS";
    public bool IsRage => Rules == "RAGE";
    public long ClockOffsetMs { get; private set; }
    public long DyingDeadline { get; set; }
    public int TurnNo { get; set; }
    private readonly List<Prediction> predictions = new List<Prediction>();

    public Fighter Side(string side) => side == "A" ? A : side == "B" ? B : null;
    public long ServerNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + ClockOffsetMs;

    public void Reset(string matchId, long maxHp, string rules = null)
    {
        MatchId = matchId;
        MaxHp = Math.Max(0, maxHp);
        Rules = rules ?? Rules;
        predictions.Clear();
        ClearDistributedActions();
        DyingDeadline = 0;
        TurnNo = 0;
        foreach (var side in new[] { A, B })
        {
            side.Hp = MaxHp;
            side.Block = side.Energy = 0;
            side.Charges = side.ChargeDamage = 0;
            side.Level = 1;
            side.Threshold = 0;
            side.UltimateReady = false;
            side.Rescues = 3;
            side.Status = new JObject();
            side.Condition = "";
        }
    }

    public void Snapshot(JObject snapshot)
    {
        Reset(snapshot.Value<string>("matchId"), snapshot.Value<long?>("maxHp") ?? 0,
            snapshot.Value<string>("rules") ?? "SLOTS");
        if (snapshot.Value<long?>("serverTime") is long time)
            ClockOffsetMs = time - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (string name in new[] { "A", "B" })
        {
            var data = snapshot["sides"]?[name];
            var side = Side(name);
            side.Hp = data?.Value<long?>("shownHp") ?? snapshot["shownHp"]?.Value<long?>(name) ??
                data?.Value<long?>("hp") ?? snapshot["hp"]?.Value<long?>(name) ?? MaxHp;
            side.Block = IsRage ? 0 :
                data?.Value<long?>("shownBlock") ?? snapshot["shownBlock"]?.Value<long?>(name) ?? 0;
        }
        ApplyState(snapshot);
    }

    public void ApplyState(JObject state)
    {
        if (state.Value<string>("matchId") != MatchId) return;
        Rules = state.Value<string>("rules") ?? Rules;
        MaxHp = Math.Max(0, state.Value<long?>("maxHp") ?? MaxHp);
        TurnNo = state.Value<int?>("turnNo") ?? TurnNo;
        if (state.Value<long?>("serverTime") is long time)
            ClockOffsetMs = time - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (string name in new[] { "A", "B" })
        {
            var data = state["sides"]?[name];
            if (data == null) continue;
            var side = Side(name);
            SetUltimate(name, data["ultimate"]);
            side.Level = data["ultimate"]?.Value<int?>("level") ?? side.Level;
            side.Rescues = data.Value<int?>("rescuesLeft") ?? side.Rescues;
            if (IsRage) { side.Block = 0; side.Status = new JObject(); }
            else if (data["status"] != null) side.Status = data["status"] is JObject status
                ? (JObject)status.DeepClone() : new JObject();
        }
    }

    public void ContinuingSnapshot(JObject snapshot)
    {
        if (snapshot.Value<string>("matchId") != MatchId) return;
        MaxHp = Math.Max(0, snapshot.Value<long?>("maxHp") ?? MaxHp);
        ApplyState(snapshot);
        foreach (string name in new[] { "A", "B" })
        {
            SetBars(name, snapshot["sides"]?[name]);
            var hp = snapshot["shownHp"]?.Value<long?>(name);
            var block = snapshot["shownBlock"]?.Value<long?>(name);
            if (hp.HasValue) Side(name).Hp = Math.Max(0, hp.Value);
            if (block.HasValue) Side(name).Block = IsRage ? 0 : Math.Max(0, block.Value);
        }
    }

    public void PredictHit(string action, string target, JObject hit)
    {
        int index = hit.Value<int>("hitIndex");
        if (Side(target) == null || predictions.Exists(p => p.Action == action && p.Hit == index)) return;
        predictions.Add(new Prediction {
            Action = action, Side = target, Hit = index,
            Hp = hit.Value<bool?>("miss") == true ? 0 : Math.Max(0, hit.Value<long?>("hpLoss") ?? 0),
            Block = hit.Value<bool?>("miss") == true ? 0 : Math.Max(0, hit.Value<long?>("blockLoss") ?? 0)
        });
    }

    public (long hp, long block) Display(string name)
    {
        var side = Side(name);
        decimal hp = side.Hp;
        decimal block = side.Block;
        ApplyDistributedOffsets(name, ref hp, ref block);
        foreach (var prediction in predictions)
            if (prediction.Side == name)
            {
                hp -= prediction.Hp;
                block -= prediction.Block;
            }
        return ((long)Math.Min(MaxHp > 0 ? MaxHp : long.MaxValue, Math.Max(0, hp)),
            IsRage ? 0 : (long)Math.Min(long.MaxValue, Math.Max(0, block)));
    }

    public void ConfirmHit(JObject payload)
    {
        if (ConfirmDistributedHit(payload)) return;
        string action = payload.Value<string>("actionId");
        int hit = payload.Value<int>("hitIndex");
        predictions.RemoveAll(p => p.Action == action && p.Hit <= hit);
        SetBars(payload.Value<string>("target"), payload);
    }

    public void SetBars(string name, JToken data, string hpField = "shownHp")
    {
        var side = Side(name);
        if (side == null || data == null) return;
        side.Hp = Math.Max(0, data.Value<long?>(hpField) ?? side.Hp);
        side.Block = IsRage ? 0 : Math.Max(0, data.Value<long?>("shownBlock") ?? side.Block);
        if (!IsRage && data["status"] != null) side.Status = data["status"] is JObject status
            ? (JObject)status.DeepClone() : new JObject();
    }

    public void ForgetAction(string action)
    {
        predictions.RemoveAll(p => p.Action == action);
        if (action == null) return;
        distributed.Remove(action);
        distributedOrder.Remove(action);
    }

    public void CompleteMatch(JObject payload)
    {
        var shownA = Display("A");
        var shownB = Display("B");
        predictions.Clear();
        ClearDistributedActions();
        DyingDeadline = 0;
        foreach (string name in new[] { "A", "B" })
        {
            var shown = name == "A" ? shownA : shownB;
            var side = Side(name);
            side.Hp = Math.Max(0, payload?["hp"]?.Value<long?>(name) ?? shown.hp);
            side.Block = IsRage ? 0 : Math.Max(0, payload?["shownBlock"]?.Value<long?>(name) ?? shown.block);
            side.UltimateReady = false;
            side.Condition = "";
        }
    }
}
