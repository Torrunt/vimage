using System;
using System.Diagnostics;
using SFML.Graphics;
using vimage.Common;
using vimage.Core;
using vimage.Files;
using vimage.Window;

namespace vimage.Display
{
    /// <summary>Plays a transition when opening, closing and changing to the next/previous image outside of slideshows.</summary>
    internal sealed class ImageTransitions(
        ViewerContext context,
        WindowManager windowManager,
        FolderNavigator folder,
        Slideshow slideshow,
        ImageTransform transform,
        ImageAppearance appearance
    ) : Module(context)
    {
        private readonly WindowManager WindowManager = windowManager;
        private readonly FolderNavigator Folder = folder;
        private readonly Slideshow Slideshow = slideshow;
        private readonly ImageTransform Transform = transform;
        private readonly ImageAppearance Appearance = appearance;

        private readonly SlideTransition Transition = new();

        private bool Playing = false;
        private int Iteration = 0;

        /// <summary>How long to keep the transition's textures after it finishes (so they can be reused when changing images multiple times).</summary>
        private const float KeepTexturesFor = 5000;

        /// <summary>Milliseconds until the transition's textures are disposed.</summary>
        private float? ReleaseTexturesIn;

        public override void Setup()
        {
            Folder.ImageChanging += OnImageChanging;
            Folder.ImageChangeFailed += OnImageChangeFailed;
        }

        public override bool NeedsTick => Playing;

        public override float? TimeUntilNextTick =>
            ReleaseTexturesIn is float ms ? Math.Max(0, ms) : null;

        public override bool Update(float deltaTime)
        {
            if (ReleaseTexturesIn is float ms)
            {
                ReleaseTexturesIn = ms - deltaTime;
                if (ReleaseTexturesIn <= 0)
                {
                    ReleaseTexturesIn = null;
                    Transition.Dispose();
                }
            }

            if (!Playing)
                return false;

            var redraw =
                !Slideshow.Active
                && Transition.Update(Math.Min(deltaTime, SlideTransition.MaxStep));
            if (Transition.InTransition && !Slideshow.Active)
                return redraw;

            // Finished
            Playing = false;
            Transition.Stop();
            ReleaseTexturesIn = KeepTexturesFor;
            WindowManager.OnImageTransitionFinished(Transition);
            return true;
        }

        /// <summary>Starts the transition (before the image is changed, so the current one can be drawn into it).</summary>
        /// <param name="direction">1 for the next image, -1 for the previous image.</param>
        private void OnImageChanging(int direction)
        {
            if (Slideshow.Active || !WindowManager.Opened)
                return;

            var (id, duration) =
                direction > 0
                    ? (Config.NextImageTransition, Config.NextImageTransitionDuration)
                    : (Config.PrevImageTransition, Config.PrevImageTransitionDuration);
            var transition = GetTransition(id);
            if (
                transition is not { Duration: > 0 }
                || !WindowManager.CanPlayImageTransition
                || Context.Image is not IDrawable image
            )
            {
                WindowManager.EndImageTransition();
                return;
            }

            var overlay = WindowManager.BeginImageTransition();
            overlay.CaptureForTransition(Transition, image, Transform.View, Appearance.ClearColour);
            Transition.Start(transition, Iteration++, duration);
            overlay.Transition = Transition;
            Playing = true;
            ReleaseTexturesIn = null;
        }

        private void OnImageChangeFailed()
        {
            if (Playing)
                Transition.Stop();
        }

        /// <summary>Starts the open transition. Returns null if there isn't one (or it can't be used).</summary>
        public SlideTransition? StartOpening()
        {
            if (
                GetTransition(Config.OpenTransition) is not { Incoming.Duration: > 0 } transition
                || !WindowManager.CanPlayImageTransition
            )
                return null;
            Transition.StartOpening(transition, Config.OpenAnimationDuration);
            Playing = true;
            ReleaseTexturesIn = null;
            return Transition;
        }

        /// <summary>Plays the close transition (if there is one). Blocks until it has finished.</summary>
        public void AwaitClosing()
        {
            if (
                GetTransition(Config.CloseTransition) is not { Outgoing.Duration: > 0 } transition
                || !WindowManager.CanPlayImageTransition
                || Context.Image is not IDrawable image
            )
                return;

            var overlay = WindowManager.BeginImageTransition();
            // (keep using the slideshow's if it's playing, so its image doesn't jump)
            var closing = overlay.Transition ??= Transition;
            overlay.CaptureForTransition(closing, image, Transform.View, Appearance.ClearColour);
            overlay.SetImageRect(overlay.ImagePos, overlay.ImageSize, false);
            closing.StartClosing(transition, Config.CloseAnimationDuration);
            if (Config.FullscreenBackgroundFade)
                overlay.FadeBackground(0);

            var clock = Stopwatch.StartNew();
            while (!closing.Finished || overlay.Animating)
            {
                FramePacer.WaitForNextFrame(Window.NativeHandle);
                overlay.DispatchEvents();
                var deltaTime = (float)clock.Elapsed.TotalMilliseconds;
                clock.Restart();
                closing.Update(Math.Min(deltaTime, SlideTransition.MaxStep));
                overlay.Animate(0, deltaTime);
                Context.Redraw();
            }
        }

        private Transition? GetTransition(string id) =>
            string.IsNullOrEmpty(id) ? null : Slideshow.GetTransitions().Find(t => t.Id == id);
    }
}
