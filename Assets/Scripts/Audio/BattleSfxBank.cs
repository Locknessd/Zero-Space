using System;
using UnityEngine;
using UnityEngine.Audio;

[CreateAssetMenu(menuName = "Battle/SFX Bank")]
public sealed partial class BattleSfxBank : ScriptableObject
{
    public enum Fighter { Both, Mankey, Pepe }
    [Serializable]
    public sealed class Group
    {
        public string id;
        [Range(0f, 1f)] public float volume = .6f;
        public Vector2 pitch = Vector2.one;
        public AudioClip[] clips = Array.Empty<AudioClip>();
        public float[] clipGains = Array.Empty<float>();
        [Tooltip("Optional trim in seconds for each variant, applied before playback.")]
        public float[] startOffsets = Array.Empty<float>();
        public AudioMixerGroup output;
        [Range(1, 8)] public int maxConcurrent = 3;
        [Tooltip("Lower numbers have higher priority. Zero uses the cue family default.")]
        [Range(0, 256)] public int priority;
        [Range(0, 2)] public float gainVariationDb = .65f;
        [Tooltip("Additional cue groups aligned to this cue, with no delayed playback. One layer level only.")]
        public string[] layers = Array.Empty<string>();
    }

    [Serializable]
    public sealed class ContactAnchor
    {
        public Avatar avatar;
        public HumanBodyBones bone;
        public Vector3 offset;
    }

    [Serializable]
    public sealed class Cue
    {
        [Min(0)] public float seconds;
        public string group;
        [Tooltip("Use knockout_fall for this landing when the receiver dies.")]
        public bool finalLanding;
        [Tooltip("Contact sampled on the receiver's animated mesh; shared by impact and damage timing.")]
        public bool hasContactPoint;
        public HumanBodyBones contactBone = HumanBodyBones.Chest;
        public Vector3 contactOffset;
        public string contactSource;
        [Tooltip("Optional visual override for this contact only; audio and damage keep their existing cue.")]
        public GameObject impactPrefab;
        [Tooltip("Emit the visual override at the attacker's authored WeaponTip instead of the receiver.")]
        public bool impactAtWeaponTip;
        public ContactAnchor[] avatarContacts = Array.Empty<ContactAnchor>();
        [Tooltip("A throw finisher deals its share of damage on the ground impact.")]
        public bool damageOnLanding;

        public bool TryContactPosition(Animator receiver, out Vector3 position)
        {
            position = Vector3.zero;
            if (!receiver || !receiver.isHuman)
                return false;
            var bone = contactBone;
            var offset = contactOffset;
            bool hasAnchor = hasContactPoint;
            foreach (var entry in avatarContacts ?? Array.Empty<ContactAnchor>())
            {
                if (entry == null || entry.avatar != receiver.avatar)
                    continue;
                bone = entry.bone;
                offset = entry.offset;
                hasAnchor = true;
                break;
            }
            if (!hasAnchor)
                return false;
            var anchor = receiver.GetBoneTransform(bone);
            if (!anchor)
                return false;
            position = anchor.TransformPoint(offset);
            return float.IsFinite(position.sqrMagnitude);
        }
    }

    [Serializable]
    public sealed class Move
    {
        public string label;
        [Tooltip("Optional character timing for a shared animation pair; Both keeps the common timeline.")]
        public Fighter fighter;
        public AnimationClip attack;
        public AnimationClip reaction;
        public Cue[] cues = Array.Empty<Cue>();
    }

    public AudioMixer mixer;
    public Group[] groups = Array.Empty<Group>();
    public Move[] moves = Array.Empty<Move>();

    public Group FindGroup(string id) => Array.Find(groups, g => g != null && g.id == id);

    public Move FindMove(CombatTripletData move)
    {
        if (move != null && move.grapple) return move.grapple.Presentation(move.grappleOutcome);
        if (move?.actionDefinition && move.actionDefinition.presentationProfile != null)
            return move.actionDefinition.presentationProfile;
        if (move?.sourcePair == null) return null;
        return FindLegacyMove(move);
    }

    Move FindLegacyMove(CombatTripletData move)
    {
        Fighter fighter = move.sourcePair.pepeAttacks ? Fighter.Pepe : Fighter.Mankey;
        return Array.Find(moves, m => m != null && m.fighter == fighter && MatchesActionName(m, move) &&
            m.attack == move.sourcePair.attack && m.reaction == move.sourcePair.reaction) ??
            Array.Find(moves, m => m != null && m.fighter == Fighter.Both && MatchesActionName(m, move) &&
                m.attack == move.sourcePair.attack && m.reaction == move.sourcePair.reaction) ??
            Array.Find(moves, m => m != null && m.fighter == fighter && m.attack == move.sourcePair.attack &&
            m.reaction == move.sourcePair.reaction) ??
            Array.Find(moves, m => m != null && m.fighter == Fighter.Both && m.attack == move.sourcePair.attack &&
                m.reaction == move.sourcePair.reaction);
    }

    private static bool MatchesActionName(Move presentation, CombatTripletData move) =>
        !string.IsNullOrEmpty(move.moveName) && (presentation.label == move.moveName ||
            (presentation.label != null && presentation.label.EndsWith(" " + move.moveName, StringComparison.Ordinal)));
}
