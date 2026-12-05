namespace FrankRetarget
{
    public sealed partial class FrankBattlePairPlayback
    {
        public bool HoldTerminalPoseOnComplete { get; set; }
        public bool IsTerminalPoseHeld { get; private set; }

        // The server can chain Ultimate -> Attack in one turn. Complete the milestones while
        // retaining the last evaluated pair, instead of entering either actor's Idle controller.
        bool TryHoldTerminalPose()
        {
            if (!HoldTerminalPoseOnComplete || lethal || ShouldHoldReceiverDown?.Invoke() == true)
                return false;
            EvaluateAt(Duration);
            ShouldHoldReceiverDown = null;
            IsTerminalPoseHeld = true;
            Playing = false;
            if (battleSfx) battleSfx.EndSequence(this);
            if (battleVfx) battleVfx.EndSequence(this);
            ReleaseEquipment();
            PublishPairCompletion(true);
            return true;
        }
    }
}
