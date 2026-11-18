using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

/// <summary>Authoritative snapshot checkpoints plus an ordered stream, scoped to one current match.</summary>
public sealed class BomEventInbox
{
    public string MatchId { get; private set; }
    public long Sequence { get; private set; }
    public bool NeedsReplay { get; private set; }
    private readonly SortedDictionary<long, JObject> pending = new SortedDictionary<long, JObject>();
    private readonly HashSet<string> seen = new HashSet<string>();
    private readonly HashSet<string> retiredMatches = new HashSet<string>();
    private readonly Queue<string> retiredOrder = new Queue<string>();

    public bool Checkpoint(JObject snapshot)
    {
        string match = snapshot?.Value<string>("matchId");
        long sequence = snapshot?.Value<long?>("latestSequence") ?? 0;
        if (match != null && (retiredMatches.Contains(match) || match == MatchId && sequence < Sequence))
            return false;
        var future = new List<JObject>();
        if (match == MatchId)
            foreach (var envelope in pending.Values)
                if (envelope.Value<long>("sequence") > (snapshot?.Value<long?>("latestSequence") ?? 0))
                    future.Add(envelope);
        if (MatchId != null && match != MatchId && retiredMatches.Add(MatchId))
        {
            retiredOrder.Enqueue(MatchId);
            if (retiredOrder.Count > 128) retiredMatches.Remove(retiredOrder.Dequeue());
        }
        MatchId = match;
        Sequence = sequence;
        pending.Clear();
        seen.Clear();
        NeedsReplay = false;
        foreach (var envelope in future) Receive(envelope);
        return true;
    }

    public void Receive(JObject envelope)
    {
        if (envelope == null) return;
        string match = envelope.Value<string>("matchId");
        string id = envelope.Value<string>("eventId");
        long sequence = envelope.Value<long?>("sequence") ?? 0;
        if (string.IsNullOrEmpty(match) || sequence < 1) return;
        if (retiredMatches.Contains(match)) return;
        if (match != MatchId)
        {
            if (envelope.Value<string>("eventType") != "MATCH_CREATED")
            {
                NeedsReplay = true;
                return;
            }
            Checkpoint(new JObject { ["matchId"] = match, ["latestSequence"] = 0 });
        }
        if (sequence <= Sequence || pending.ContainsKey(sequence) || id != null && seen.Contains(id)) return;
        pending.Add(sequence, envelope);
        if (id != null) seen.Add(id);
        if (sequence > Sequence + 1) NeedsReplay = true;
    }

    public bool TryDispatch(Action<JObject> receiver)
    {
        if (!pending.TryGetValue(Sequence + 1, out var envelope)) return false;
        receiver(envelope);
        pending.Remove(++Sequence);
        NeedsReplay = pending.Count > 0 && !pending.ContainsKey(Sequence + 1);
        return true;
    }
}
