using System;
using System.Text;
using UnityEngine;
using ZeroSpace.Showcase;

namespace FrankRetarget.Editor
{
    public static partial class PepeShowcaseCapture
    {
        static void ValidateStageClearance(PepeAttackShowcase showcase, StringBuilder report)
        {
            float minimumY = float.PositiveInfinity;
            int checkedFrames = 0;
            showcase.Restart();
            int first = Mathf.CeilToInt(showcase.library.introSeconds * 60);
            int end = Mathf.CeilToInt(showcase.library.Duration * 60);
            for (int frame = first; frame < end; frame++)
            {
                showcase.Evaluate(frame / 60f, 1f / 60, false);
                var director = showcase.director;
                minimumY = Mathf.Min(minimumY, director.output.transform.position.y);
                if (minimumY < director.MinimumCameraY - .0001f)
                    throw new InvalidOperationException("Camera crossed the stage floor at frame " + frame);
                checkedFrames++;
            }
            var presentation = showcase.presentation;
            if (presentation.heading.gameObject.activeSelf || presentation.takeTitle.gameObject.activeSelf ||
                presentation.counter.gameObject.activeSelf || presentation.progress.gameObject.activeSelf)
                throw new InvalidOperationException("Combat HUD must be hidden in the revised cat trailers.");
            report.AppendLine("PASS " + showcase.CharacterName + ": " + checkedFrames +
                " action frames above floor; minimum Y=" + minimumY.ToString("F4") +
                "m; required=" + showcase.director.MinimumCameraY.ToString("F4") + "m; combat HUD hidden.");
        }
    }
}
