using System;
using SFML.Graphics;
using vimage.Common;
using vimage.Core;
using vimage.Files;
using vimage.Window;

namespace vimage.Display
{
    /// <summary>Plays a transition when changing to the next/previous image outside of slideshows.</summary>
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

        public override void Setup()
        {
            Folder.ImageChanging += OnImageChanging;
            Folder.ImageChangeFailed += OnImageChangeFailed;
        }

        public override bool NeedsTick => Playing;

        public override bool Update(float deltaTime)
        {
            if (!Playing)
                return false;

            var redraw =
                !Slideshow.Active
                && Transition.Update(Math.Min(deltaTime, SlideTransition.MaxStep));
            if (Transition.InTransition && !Slideshow.Active)
                return redraw;

            // Finished
            Playing = false;
            Transition.Dispose();
            WindowManager.OnImageTransitionFinished(Transition);
            return true;
        }

        /// <summary>Starts the transition (before the image is changed, so the current one can be drawn into it).</summary>
        /// <param name="direction">1 for the next image, -1 for the previous image.</param>
        private void OnImageChanging(int direction)
        {
            if (Slideshow.Active || !WindowManager.Opened)
                return;

            var transition = GetTransition(
                direction > 0 ? Config.NextImageTransition : Config.PrevImageTransition
            );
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
            Transition.Start(transition, Iteration++);
            overlay.Transition = Transition;
            Playing = true;
        }

        private void OnImageChangeFailed()
        {
            if (Playing)
                Transition.Stop();
        }

        private Transition? GetTransition(string id) =>
            string.IsNullOrEmpty(id) ? null : Slideshow.GetTransitions().Find(t => t.Id == id);
    }
}
