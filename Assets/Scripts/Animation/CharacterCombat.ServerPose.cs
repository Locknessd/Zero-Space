using UnityEngine;

public partial class CharacterCombat
{
    private ServerDownPose serverDownPose;
    private bool serverDownHeld;
    private bool serverDownConfirmed;
    private bool resumeServerAnimator;
    public bool HasServerDownPose => serverDownPose != null && serverDownPose.IsDown &&
        serverDownPose.ValidFor(animator);
    public bool IsServerDownPoseHeld => serverDownHeld;

    /// <summary>Called at the grounded source-motion endpoint, before its model/recovery is restored.</summary>
    public void CacheServerDownPose()
    {
        if (animator && animator.isHuman) serverDownPose = new ServerDownPose(animator);
    }

    /// <summary>Server DYING_STARTED / MATCH_ENDED confirms the held pose as a death state.</summary>
    public void HoldServerDownPose()
    {
        if (!serverDownHeld || !HasServerDownPose) ResetCombat();
        HoldDownPose(true);
    }

    /// <summary>Skip get-up at zero displayed HP without cancelling the pair or deciding the match result.</summary>
    internal bool HoldSourceDownPose() => HoldDownPose(false);

    private bool HoldDownPose(bool confirmed)
    {
        if (!HasServerDownPose && !CacheFallbackServerDownPose())
        {
            Debug.LogError("[BOM] No calibrated down pose for " + name + "; raw reaction sampling was skipped.");
            return false;
        }
        serverDownConfirmed |= confirmed;
        if (serverDownConfirmed) IsDead = true;
        _hasGetUp = false;
        _expectedState = 0;
        animator.SetBool("HasGetUp", false);
        animator.SetBool("IsDead", IsDead);
        if (!serverDownHeld) resumeServerAnimator = animator.enabled;
        animator.enabled = false;
        animator.speed = 0;
        serverDownHeld = true;
        serverDownPose.Apply();
        return true;
    }

    public void ResetCombatKeepingServerDownPose()
    {
        if (!this) return;
        bool held = serverDownHeld && HasServerDownPose;
        bool confirmed = serverDownConfirmed;
        ResetCombat();
        if (held) HoldDownPose(confirmed);
    }

    public void ReleaseUnconfirmedServerDownPose()
    {
        if (serverDownHeld && !serverDownConfirmed) ClearServerDownPose();
    }

    private void LateUpdate()
    {
        if (serverDownHeld && HasServerDownPose) serverDownPose.Apply();
    }

    private void ReleaseServerDownHold()
    {
        if (!serverDownHeld) return;
        serverDownHeld = false;
        serverDownConfirmed = false;
        if (animator)
        {
            animator.enabled = resumeServerAnimator;
            animator.speed = 1;
        }
    }

    public void ClearServerDownPose()
    {
        ReleaseServerDownHold();
        serverDownPose = null;
    }
}
