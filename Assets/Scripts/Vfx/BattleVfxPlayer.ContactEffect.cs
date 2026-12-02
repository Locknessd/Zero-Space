using UnityEngine;

public sealed partial class BattleVfxPlayer
{
    void PlayContactEffect(BattleSfxBank.Cue cue, Vector3 contact, bool heavy)
    {
        Vector3 position = contact;
        bool directed = UltimateActive;
        Quaternion rotation = directed ? Quaternion.identity : ContactRotation(cue);
        var actor = owner ? owner.AttackerActor : null;
        if (cue.impactAtWeaponTip && actor && (directed || cue.impactPrefab) &&
            actor.TryGetSourceWeaponTip(out Vector3 tip, out Vector3 direction))
        {
            position = tip;
            rotation = Quaternion.LookRotation(direction);
        }
        string group = heavy ? "heavy_hit" : "light_hit";
        if (directed)
        {
            PlayedEffectCount++;
            var marker = ultimate.MarkContact(position, rotation);
            EffectPlayed?.Invoke(group, marker);
            return;
        }
        var prefab = cue.impactPrefab ? cue.impactPrefab : ContactPrefab(cue, heavy);
        float scale = sequenceImpactScale * (heavy ? heavyContactScale : lightContactScale);
        Spawn(prefab, position, rotation, scale, group);
    }
}
