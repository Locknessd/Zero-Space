using UnityEngine;
using ZeroSpace.Showcase;

namespace MemeArena
{
    // Used only by the isolated character trailer scene; production keeps its combat event adapter.
    [DefaultExecutionOrder(15000)]
    public sealed class MemeArenaShowcaseCrowd : MonoBehaviour
    {
        public PepeAttackShowcase showcase;
        public MemeCrowdReactionManager crowd;
        int take = -1;
        int nextCue;
        float previousTime = -1;

        void LateUpdate()
        {
            if (!showcase || !crowd) return;
            if (showcase.SequenceTime < previousTime)
            {
                take = -1;
                nextCue = 0;
                crowd.ResetReactions();
            }
            previousTime = showcase.SequenceTime;
            if (showcase.SequenceTime < showcase.library.introSeconds) return;
            int selected = showcase.TakeIndex;
            if (selected < 0 || selected >= showcase.library.takes.Length) return;
            if (selected != take)
            {
                take = selected;
                nextCue = 0;
                crowd.OnRoundStart();
            }
            var cues = showcase.library.takes[selected].cues;
            while (nextCue < cues.Length && cues[nextCue].seconds <= showcase.AttackTime)
            {
                var cue = cues[nextCue++];
                if (cue.swing || cue.gun)
                    crowd.React(MemeCrowdSide.Neutral, MemeCrowdReaction.Jump, .8f, .55f);
            }
        }
    }
}
