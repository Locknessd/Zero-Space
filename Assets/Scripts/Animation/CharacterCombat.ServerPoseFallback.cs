using System;
using FrankRetarget;
using UnityEngine;
using UnityEngine.SceneManagement;

public partial class CharacterCombat
{
    // A late join has no cached finish. Sample a calibrated source receiver, never a raw controller reaction.
    private bool CacheFallbackServerDownPose()
    {
        var move = Array.Find(lightCombatMoves ?? Array.Empty<CombatTripletData>(), candidate =>
            candidate != null && candidate.moveName == "Light_JPBOM" && candidate.sourcePair?.Valid == true);
        if (move == null || !Initialize()) return false;
        var before = new ServerDownPose(animator);
        bool enabled = animator.enabled;
        float speed = animator.speed;
        var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Vector3 anchor = hips.position;
        GameObject samplingRoot = null;
        FrankTestActor actor = null;
        try
        {
            var pair = move.sourcePair;
            samplingRoot = new GameObject(name + " server down-pose sample");
            SceneManager.MoveGameObjectToScene(samplingRoot, gameObject.scene);
            samplingRoot.transform.SetPositionAndRotation(animator.transform.position, animator.transform.rotation);
            actor = samplingRoot.AddComponent<FrankTestActor>();
            actor.characterName = name;
            actor.character = animator;
            actor.ConfigureSource(pair.receiverDriver, pair.reaction, false, false, pair.unarmedIndex >= 0,
                preserveCharacterScale: true);
            actor.SetReactionTrack(pair.reactions, false);
            float duration = BomAnimationTimeline.Duration(move);
            actor.Evaluate(pair.reactions ? duration : Mathf.Max(0, duration - pair.reactionDelay));
            if (move.grounding) move.grounding.Apply(duration, null, animator);
            if (!move.grounding || !move.grounding.ReplacesReceiverFloorLift(animator.avatar))
            {
                var samples = pair.receiverFloorLift;
                if (samples != null && samples.Length > 0)
                {
                    float frame = Mathf.Min(duration * FrankBattlePair.ReceiverFloorSamplesPerSecond,
                        samples.Length - 1);
                    int index = (int)frame;
                    float lift = Mathf.Lerp(samples[index], samples[Mathf.Min(index + 1, samples.Length - 1)],
                        frame - index);
                    hips.position += Vector3.up * Mathf.Max(0, lift);
                }
            }
            // Keep the body on its current lane and at its current horizontal location for snapshot-only joins.
            hips.position = new Vector3(anchor.x, hips.position.y, anchor.z);
            CacheServerDownPose();
            return HasServerDownPose;
        }
        catch (Exception exception)
        {
            Debug.LogError("[BOM] Calibrated down pose failed for " + name + ": " + exception.Message);
            return false;
        }
        finally
        {
            if (actor) actor.Clear();
            if (samplingRoot)
            {
                if (Application.isPlaying) Destroy(samplingRoot);
                else DestroyImmediate(samplingRoot);
            }
            before.Apply();
            animator.enabled = enabled;
            animator.speed = speed;
        }
    }
}
