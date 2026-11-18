using System.Collections;
using UnityEngine;

public partial class CombatPositioningController
{
    [Header("Standing arena stability")]
    [SerializeField] private bool keepArenaCentered = true;
    [SerializeField, Min(1)] private float maximumStandingSeparation = 4;
    [SerializeField, Range(0, .5f)] private float arenaReturnSeconds = .22f;
    private float arenaCenterX;
    private float initialSide = 1;
    private bool arenaCaptured;
    private float observedAttackRange;
    private Coroutine arenaCorrection;
    public int ArenaCorrectionCount { get; private set; }
    public float ArenaCenterX => arenaCenterX;

    private void CaptureArena()
    {
        CancelArenaCorrection();
        arenaCaptured = leftFighter && rightFighter;
        if (!arenaCaptured) return;
        arenaCenterX = (leftFighter.position.x + rightFighter.position.x) * .5f;
        initialSide = leftFighter.position.x >= rightFighter.position.x ? 1 : -1;
        observedAttackRange = Mathf.Abs(leftFighter.position.x - rightFighter.position.x);
    }

    private bool CanStabilizeArena()
    {
        if (!keepArenaCentered || !arenaCaptured || !leftFighter || !rightFighter) return false;
        if (!_leftCombat) _leftCombat = leftFighter.GetComponentInParent<CharacterCombat>();
        if (!_rightCombat) _rightCombat = rightFighter.GetComponentInParent<CharacterCombat>();
        // Never translate an active pair, held death pose, DYING pose or defeated character.
        return _leftCombat && _rightCombat && !_leftCombat.IsBusy && !_rightCombat.IsBusy &&
            !_leftCombat.IsDead && !_rightCombat.IsDead &&
            !_leftCombat.IsServerDownPoseHeld && !_rightCombat.IsServerDownPoseHeld;
    }

    public bool TryGetArenaTargets(out Vector3 left, out Vector3 right)
    {
        left = leftFighter ? leftFighter.position : Vector3.zero;
        right = rightFighter ? rightFighter.position : Vector3.zero;
        if (!CanStabilizeArena()) return false;
        if (!float.IsFinite(left.x) || !float.IsFinite(right.x)) return false;
        float side = Mathf.Abs(left.x - right.x) > .001f ? Mathf.Sign(left.x - right.x) : initialSide;
        float limit = Mathf.Max(maximumStandingSeparation, observedAttackRange);
        float separation = Mathf.Min(Mathf.Abs(left.x - right.x), limit);
        left.x = arenaCenterX + side * separation * .5f;
        right.x = arenaCenterX - side * separation * .5f;
        return true;
    }

    public bool ConstrainArenaNow()
    {
        CancelArenaCorrection();
        if (!TryGetArenaTargets(out var left, out var right)) return false;
        bool changed = Mathf.Abs(leftFighter.position.x - left.x) > .001f ||
            Mathf.Abs(rightFighter.position.x - right.x) > .001f;
        if (!changed) return false;
        leftFighter.position = left;
        rightFighter.position = right;
        ArenaCorrectionCount++;
        return true;
    }

    private Vector3 ArenaApproachTarget(Transform target)
    {
        if (!TryGetArenaTargets(out var left, out var right)) return target.position;
        return target == leftFighter ? left : right;
    }

    private void StabilizeArena()
    {
        CancelArenaCorrection();
        if (!TryGetArenaTargets(out var left, out var right)) return;
        if (Mathf.Abs(leftFighter.position.x - left.x) < .001f &&
            Mathf.Abs(rightFighter.position.x - right.x) < .001f) return;
        if (!Application.isPlaying || !isActiveAndEnabled || arenaReturnSeconds <= 0)
        {
            ConstrainArenaNow();
            return;
        }
        arenaCorrection = StartCoroutine(ReturnToArena(left, right));
    }

    private IEnumerator ReturnToArena(Vector3 leftTarget, Vector3 rightTarget)
    {
        float leftStart = leftFighter.position.x;
        float rightStart = rightFighter.position.x;
        float elapsed = 0;
        ArenaCorrectionCount++;
        while (elapsed < arenaReturnSeconds && CanStabilizeArena())
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.SmoothStep(0, 1, elapsed / arenaReturnSeconds);
            // Only horizontal placement is owned here. Preserve grounding and the depth controller.
            var left = leftFighter.position;
            var right = rightFighter.position;
            left.x = Mathf.Lerp(leftStart, leftTarget.x, progress);
            right.x = Mathf.Lerp(rightStart, rightTarget.x, progress);
            leftFighter.position = left;
            rightFighter.position = right;
            yield return null;
        }
        arenaCorrection = null;
    }

    private void CancelArenaCorrection()
    {
        if (arenaCorrection != null) StopCoroutine(arenaCorrection);
        arenaCorrection = null;
    }

    private void OnDisable() => CancelArenaCorrection();
}
