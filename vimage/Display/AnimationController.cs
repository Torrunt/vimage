using System;
using System.Diagnostics;
using vimage.Core;
using Action = vimage.Common.Action;

namespace vimage.Display
{
    /// <summary>Playback controls for animated images.</summary>
    internal sealed class AnimationController(ViewerContext context) : Module(context)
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

        public override float? TimeUntilNextTick =>
            Context.Image is AnimatedImage { Playing: true } animatedImage
                ? animatedImage.TimeUntilNextFrame
                : null;

        /// <summary>Time since the image changed (until its first update).</summary>
        private readonly Stopwatch SinceImageChanged = new();

        public override void OnChangeImage() => SinceImageChanged.Restart();

        public override bool Update(float deltaTime)
        {
            // If the image just changed, only count the time since then
            // (deltaTime can include time from before it, which would skip the start of the animation)
            if (SinceImageChanged.IsRunning)
            {
                deltaTime = Math.Min(deltaTime, (float)SinceImageChanged.Elapsed.TotalMilliseconds);
                SinceImageChanged.Reset();
            }
            return Context.Image is AnimatedImage animatedImage && animatedImage.Update(deltaTime);
        }

        private void SetFrame(int frame)
        {
            if (frame < 0 || Context.Image is not AnimatedImage animatedImage)
                return;
            _ = animatedImage.SetFrame(frame);
            Context.Updated = true;
        }

        public void NextFrame()
        {
            if (Context.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.NextFrame();
            Context.Update();
        }

        public void PrevFrame()
        {
            if (Context.Image is not AnimatedImage animatedImage)
                return;

            if (animatedImage.Playing)
                animatedImage.Stop();
            animatedImage.PrevFrame();
            Context.Update();
        }

        public bool ToggleAnimation(int val = -1)
        {
            if (Context.Image is not AnimatedImage animatedImage)
                return false;

            if ((val == -1 && animatedImage.Playing) || val == 0)
                animatedImage.Stop();
            else if (val != 0)
                animatedImage.Play();

            return animatedImage.Playing;
        }

        public void AdjustPlaybackSpeed(float increment = 1)
        {
            if (Context.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = Math.Max(
                Config.AdjustPlaybackSpeedAmount / 100f,
                (float)Math.Round(animatedImage.SpeedMultiplier + increment, 2)
            );
        }

        public void SetPlaybackSpeed(float speed = 1)
        {
            if (Context.Image is not AnimatedImage animatedImage)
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
            if (Context.Image is not AnimatedImage animatedImage)
                return;
            animatedImage.SpeedMultiplier = 1;
        }
    }
}
