using System;
using UnityEngine;

namespace ZeroSpace.Showcase
{
    public sealed partial class PepeAttackShowcase
    {
        BattleCharacterCatalog rosterCatalog;
        string rosterCharacterId;
        Vector3 rosterHeadTop;
        string RosterCharacterName => rosterCatalog
            ? rosterCatalog.Find(rosterCharacterId)?.displayName.ToUpperInvariant() : null;

        public void SetRosterCharacter(BattleCharacterCatalog catalog, string id)
        {
            var entry = catalog ? catalog.Find(id) : null;
            if (entry == null || !entry.prefab || entry.referenceHeight <= .001f)
                throw new ArgumentException("Choose a calibrated battle character: " + id);
            rosterCatalog = catalog;
            rosterCharacterId = entry.id;
            customCharacterPrefab = entry.prefab;
            SetCharacter(2);
        }

        void ConfigureRosterAppearance(GameObject replacement)
        {
            if (!rosterCatalog)
                return;
            var entry = rosterCatalog.Find(rosterCharacterId);
            replacement.name = entry.displayName;
            replacement.transform.localScale = Vector3.one * (rosterCatalog.characterHeight / entry.referenceHeight);
            var appearance = replacement.AddComponent<BattleCharacterAppearance>();
            appearance.catalog = rosterCatalog;
            appearance.initialCharacterId = entry.id;
            var head = replacement.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
            rosterHeadTop = head.InverseTransformPoint(replacement.transform.position +
                Vector3.up * rosterCatalog.characterHeight);
        }

        public void EncapsulateRosterHead(ref Bounds bounds, Quaternion viewRotation)
        {
            if (!rosterCatalog)
                return;
            var head = character.GetBoneTransform(HumanBodyBones.Head);
            var top = head.TransformPoint(rosterHeadTop);
            var inverse = Quaternion.Inverse(viewRotation);
            bounds.Encapsulate(inverse * top);
            var center = Vector3.Lerp(head.position, top, .5f);
            float radius = Vector3.Distance(head.position, top) * .6f;
            for (int corner = 0; corner < 8; corner++)
                bounds.Encapsulate(inverse * (center + radius * new Vector3(
                    (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1)));
        }
    }
}
