using System;
using vimage.Display;
using Action = vimage.Common.Action;

namespace vimage.Modules
{
    /// <summary>Playback controls for animated images.</summary>
    internal sealed class AnimationController(ImageViewer viewer) : Module(viewer)
    {
        public override void Setup()
        {
            AddAction(Action.NextFrame, NextFrame, whileHeld: true);
            AddAction(Action.PrevFrame, PrevFrame, whileHeld: true);
            AddAction(Action.PauseAnimation, () => ToggleAnimation());
            AddAction(
                Action.PlaybackSpeedIncrease,
                () => AdjustPlaybackSpeed(Config.AdjustPlaybackSpeedAmount / 100f),
                whileHeld: true
            );
            AddAction(
                Action.PlaybackSpeedDecrease,
                () => AdjustPlaybackSpeed(-(Config.AdjustPlaybackSpeedAmount / 100f)),
                whileHeld: true
            );
            AddAction(Action.PlaybackSpeedReset, ResetPlaybackSpeed);

            AddArgument<float>("-speed", SetPlaybackSpeed);
            AddArgument<int>("-frame", SetFrame);
            AddToggleArgument("-animation", ToggleAnimation);
        }

        public override bool NeedsTick => Viewer.Image is AnimatedImage { Playing: true };

        public override bool Update(float deltaTime) =>
            Viewer.Image is AnimatedImage animatedImage && animatedImage.Update(deltaTime);

        private void SetFrame(int frame)
        {
            if (frame < 0 || Viewer.Image is not AnimatedImage animatedImage)
                return;
            _ = animatedImage.SetFrame(frame);
            Viewer.Updated = true;
        }

        public void NextFrame()
        {
            if (Viewer.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.NextFrame();
            Viewer.Update();
        }

        public void PrevFrame()
        {
            if (Viewer.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.PrevFrame();
            Viewer.Update();
        }

        public bool ToggleAnimation(int val = -1)
        {
            if (Viewer.Image is not AnimatedImage animatedImage)
                return false;

            if ((val == -1 && animatedImage.Playing) || val == 0)
                animatedImage.Stop();
            else if (val != 0)
                animatedImage.Play();

            return animatedImage.Playing;
        }

        public void AdjustPlaybackSpeed(float increment = 1)
        {
            if (Viewer.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = Math.Max(
                Config.AdjustPlaybackSpeedAmount / 100f,
                (float)Math.Round(animatedImage.SpeedMultiplier + increment, 2)
            );
        }

        public void SetPlaybackSpeed(float speed = 1)
        {
            if (Viewer.Image is not AnimatedImage animatedImage)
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
            if (Viewer.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = 1;
        }
    }
}
