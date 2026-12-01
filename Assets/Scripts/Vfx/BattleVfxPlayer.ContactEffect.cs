using UnityEngine;

public sealed partial class BattleVfxPlayer
{
    void PlayContactEffect(BattleSfxBank.Cue cue, Vector3 contact, bool heavy)
    {
        var prefab = cue.impactPrefab ? cue.impactPrefab : ContactPrefab(cue, heavy);
        Vector3 position = contact;
        Quaternion rotation = ContactRotation(cue);
        var actor = owner ? owner.AttackerActor : null;
        if (cue.impactPrefab && cue.impactAtWeaponTip && actor &&
            actor.TryGetSourceWeaponTip(out Vector3 tip, out Vector3 direction))
        {
            position = tip;
            rotation = Quaternion.LookRotation(direction);
        }
        float scale = sequenceImpactScale * (heavy ? heavyContactScale : lightContactScale);
        if (ultimate && ultimate.Directing(owner)) scale *= .58f;
        Spawn(prefab, position, rotation, scale,
            heavy ? "heavy_hit" : "light_hit");
    }
}
