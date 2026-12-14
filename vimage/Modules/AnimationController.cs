using System;
using vimage.Display;

namespace vimage.Modules
{
    /// <summary>Playback controls for animated images.</summary>
    internal sealed class AnimationController(ImageViewer viewer)
    {
        public void NextFrame()
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.NextFrame();
            viewer.Update();
        }

        public void PrevFrame()
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.PrevFrame();
            viewer.Update();
        }

        public bool ToggleAnimation(int val = -1)
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return false;

            if ((val == -1 && animatedImage.Playing) || val == 0)
                animatedImage.Stop();
            else if (val != 0)
                animatedImage.Play();

            return animatedImage.Playing;
        }

        public void AdjustPlaybackSpeed(float increment = 1)
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = Math.Max(
                viewer.Config.AdjustPlaybackSpeedAmount / 100f,
                (float)Math.Round(animatedImage.SpeedMultiplier + increment, 2)
            );
        }

        public void SetPlaybackSpeed(float speed = 1)
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return;

            if (speed == 0)
            {
                animatedImage.Stop();
                return;
            }
            animatedImage.SpeedMultiplier = speed;
            if (!animatedImage.Playing)
                animatedImage.Play();
        }

        public void ResetPlaybackSpeed()
        {
            if (viewer.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = 1;
        }
    }
}
