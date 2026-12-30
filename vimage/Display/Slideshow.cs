using System;
using System.Collections.Generic;
using System.Linq;
using SFML.Graphics;
using SFML.System;
using vimage.Common;
using vimage.Core;
using vimage.Files;
using vimage.Window;
using Action = vimage.Common.Action;

namespace vimage.Display
{
    /// <summary>Plays a Slideshow using the images in a folder with transitions between them.</summary>
    internal sealed class Slideshow(
        ViewerContext context,
        WindowManager windowManager,
        FolderNavigator folder,
        ImageTransform transform,
        ImageAppearance appearance
    ) : Module(context)
    {
        private readonly WindowManager WindowManager = windowManager;
        private readonly FolderNavigator Folder = folder;
        private readonly ImageTransform Transform = transform;
        private readonly ImageAppearance Appearance = appearance;

        public bool Active { get; private set; } = false;
        public bool Shuffle { get; private set; } = false;

        private readonly HashSet<string> Selected = [];

        private Transition? CurrentTransition;
        private Transition? NextTransition;
        private List<Transition>? LoadedTransitions;
        private readonly SlideTransition Transition = new();

        /// <summary>Number of images shown since the slideshow started.</summary>
        private int SlideIndex = 0;

        /// <summary>Milliseconds each image is shown for.</summary>
        private int Interval;

        /// <summary>Fallback for showing animations when there's no interval.</summary>
        private const int DefaultShowingTime = 5000;

        /// <summary>Milliseconds until the next image.</summary>
        private float TimeRemaining = 0;
        private bool Advancing = false;

        private bool ConfigShuffle;
        private List<string> ConfigTransitions = [];
        private int ConfigInterval;

        /// <summary>If true; fullscreen is exited when the slideshow stops.</summary>
        private bool EnteredFullscreen = false;

        private int FittedRotation = 0;

        private readonly List<string> ShuffleOrder = [];
        private int ShufflePosition = 0;
        private string ShuffleStart = "";
        private static readonly Random rnd = new();

        /// <summary>The max images to attempt to load when changing image.</summary>
        private const int MaxLoadAttempts = 10;

        /// <summary>The longest a single frame can move the transition along (so a slow image load doesn't skip the transition).</summary>
        private const float MaxTransitionStep = 50;

        public override void Setup()
        {
            ApplyConfigChanges(force: true);

            AddAction(
                Action.ToggleSlideshow,
                () => Toggle(),
                isChecked: () => Active,
                needsFile: true
            );
            AddAction(
                Action.ToggleSlideshowShuffle,
                () => ToggleShuffle(),
                isChecked: () => Shuffle,
                needsFile: true
            );
            Context.Actions.RegisterList(
                Action.SlideshowTransitions,
                () =>
                    GetTransitions()
                        .Select(t => new MenuListEntry(
                            t.Name,
                            () => ToggleTransition(t.Id),
                            () => Selected.Contains(t.Id),
                            KeepOpen: true
                        )),
                needsFile: true
            );

            AddToggleArgument("-slideshow", Toggle);
            AddToggleArgument("-slideshowShuffle", ToggleShuffle);
            AddArgument<string>("-slideshowTransitions", SetTransitions);
            AddArgument<int>("-slideshowInterval", SetInterval);

            Context.Actions.Starting += OnActionStarting;
            Context.Actions.AddInterceptor(InterceptAction);
        }

        public override void OnConfigReloaded()
        {
            LoadedTransitions = null;
            ApplyConfigChanges();
            // Refetch transition in-case it was edited
            NextTransition = PickTransition(CurrentTransition?.Id);
        }

        private void ApplyConfigChanges(bool force = false)
        {
            if (force || Config.SlideshowShuffle != ConfigShuffle)
            {
                ConfigShuffle = Config.SlideshowShuffle;
                ToggleShuffle(ConfigShuffle ? 1 : 0);
            }
            if (force || !Config.SlideshowTransitions.SequenceEqual(ConfigTransitions))
            {
                ConfigTransitions = [.. Config.SlideshowTransitions];
                Selected.Clear();
                Selected.UnionWith(ConfigTransitions);
            }
            if (force || Config.SlideshowInterval != ConfigInterval)
            {
                ConfigInterval = Config.SlideshowInterval;
                Interval = LimitInterval(ConfigInterval);
                TimeRemaining = Interval;
            }
        }

        #region Transitions

        private List<Transition> GetTransitions() =>
            LoadedTransitions ??= [.. Transitions.Get(Config).Select(t => t.ToTransition())];

        /// <summary>A random transition from the selected ones.</summary>
        /// <param name="exclude">Id of a transition to not pick (unless it's the only one), so the same one isn't used twice in a row.</param>
        private Transition? PickTransition(string? exclude)
        {
            var options = GetTransitions().Where(t => Selected.Contains(t.Id)).ToList();
            if (options.Count > 1 && exclude != null)
                options.RemoveAll(t => t.Id == exclude);
            return options.Count == 0 ? null : options[rnd.Next(options.Count)];
        }

        /// <summary>Selects/unselects a transition (from the context menu).</summary>
        private void ToggleTransition(string id)
        {
            if (!Selected.Remove(id))
                Selected.Add(id);
            NextTransition = PickTransition(CurrentTransition?.Id);
        }

        /// <summary>Selects transitions from a comma separated list of ids or names.</summary>
        private void SetTransitions(string names)
        {
            var selected = names.Split(
                ',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries
            );
            Selected.Clear();
            Selected.UnionWith(
                GetTransitions()
                    .Where(t =>
                        selected.Contains(t.Id)
                        || selected.Contains(t.Name, StringComparer.OrdinalIgnoreCase)
                    )
                    .Select(t => t.Id)
            );

            // If still on the first image, switch it to the new transition
            if (Active && SlideIndex == 0 && !Transition.InTransition)
            {
                CurrentTransition = PickTransition(null);
                NextTransition = PickTransition(CurrentTransition?.Id);
                StartShowing(0);
            }
            else
                NextTransition = PickTransition(CurrentTransition?.Id);
        }

        /// <summary>Starts animating the current image for the time it's shown (with its transition's showing layer).</summary>
        /// <param name="incomingDuration">Milliseconds the image takes to come in.</param>
        private void StartShowing(float incomingDuration) =>
            Transition.StartShowing(
                CurrentTransition?.Showing,
                incomingDuration
                    + (Interval > 0 ? Interval : DefaultShowingTime)
                    + (NextTransition?.Duration ?? 0),
                SlideIndex
            );

        #endregion

        #region Starting/Stopping

        public bool Toggle(int val = -1)
        {
            var on = val == -1 ? !Active : val == 1;
            if (on)
                Start();
            else
                Stop();
            return Active;
        }

        private void Start()
        {
            if (Active || Context.File == "")
                return;

            // Don't start if there are no other images to show
            // (if vimage is still opening, skip this check for now)
            if (WindowManager.Opened && !Folder.HasOtherImages())
                return;

            Active = true;
            Folder.AlwaysLoop = true;
            ResetShuffleOrder();

            SlideIndex = 0;
            CurrentTransition = PickTransition(null);
            NextTransition = PickTransition(CurrentTransition?.Id);
            StartShowing(0);

            EnteredFullscreen = !WindowManager.FullscreenOrOpeningInFullscreen;
            if (EnteredFullscreen)
                WindowManager.ToggleFullscreen(1);

            FitToScreen();
            if (WindowManager.Opened)
            {
                WindowManager.SmoothZoomPending = true;
                Context.Updated = true;
            }
            TimeRemaining = Interval;
        }

        private void Stop()
        {
            if (!Active)
                return;
            Active = false;
            Folder.AlwaysLoop = false;

            Transition.Dispose();
            CurrentTransition = null;
            NextTransition = null;
            WindowManager.Overlay?.Transition = null;

            if (EnteredFullscreen)
            {
                EnteredFullscreen = false;
                WindowManager.ToggleFullscreen(0);
            }
            Context.Redraw();
        }

        public bool ToggleShuffle(int val = -1)
        {
            Shuffle = val == -1 ? !Shuffle : val == 1;
            ResetShuffleOrder();
            return Shuffle;
        }

        private static int LimitInterval(int milliseconds) =>
            milliseconds <= 0 ? 0 : Math.Max(100, milliseconds);

        private void SetInterval(int milliseconds)
        {
            Interval = LimitInterval(milliseconds);
            // Restart the countdown with the new interval
            TimeRemaining = Interval;
            if (Active && !Transition.InTransition)
                StartShowing(0);
        }

        #endregion

        #region Updating

        /// <summary>Waiting for an animation to play at least once before changing image.</summary>
        private bool WaitingForAnimation =>
            TimeRemaining <= 0 && Context.Image is AnimatedImage { Playing: true, LoopCount: < 1 };

        public override bool NeedsTick => Active && Transition.Animating;

        public override float? TimeUntilNextTick =>
            Active && Interval > 0 && !Transition.Animating && !WaitingForAnimation
                ? Math.Max(0, TimeRemaining)
                : null;

        public override bool Update(float deltaTime)
        {
            if (!Active)
                return false;

            // Fullscreen was exited
            if (WindowManager.Opened && !WindowManager.Fullscreen)
            {
                EnteredFullscreen = false;
                Stop();
                return false;
            }

            // Rotated by the user - fit it to the screen again (so it stays in view)
            if (Transform.Rotation != FittedRotation)
                FitToScreen();

            // Set the overlay window's transition
            if (WindowManager.Overlay is { } overlay && overlay.Transition != Transition)
                overlay.Transition = Transition;

            var redraw = Transition.Update(Math.Min(deltaTime, MaxTransitionStep));

            // Show image for a set amount of time
            if (Transition.InTransition || Interval == 0)
                return redraw;
            TimeRemaining -= deltaTime;
            if (TimeRemaining > 0 || WaitingForAnimation)
                return redraw;

            Advance(ShowNext);
            return true;
        }

        /// <summary>Changes to another image (with the transition).</summary>
        /// <param name="change">Changes the image, returns false if it didn't change.</param>
        private void Advance(Func<bool> change, bool byUser = false)
        {
            TimeRemaining = Interval;

            // Draw the current image into the transition before it's changed
            var overlay = WindowManager.Overlay;
            var transition = NextTransition;
            if (overlay is { IsFullscreen: true } && transition is { Duration: > 0 })
            {
                overlay.CaptureForTransition(
                    Transition,
                    Context.Image as IDrawable,
                    Transform.View,
                    Appearance.ClearColour
                );
                Transition.Start(transition, SlideIndex + 1);
                overlay.Transition = Transition;
            }

            bool changed;
            Advancing = true;
            try
            {
                changed = change();
            }
            finally
            {
                Advancing = false;
            }

            if (!changed)
            {
                Transition.Stop();
                Context.Redraw();

                // No other images could be loaded
                if (!byUser)
                    Stop();
                return;
            }

            SlideIndex++;
            CurrentTransition = transition;
            NextTransition = PickTransition(transition?.Id);
            StartShowing(transition?.Duration ?? 0);
        }

        private bool HasPrevious => Shuffle ? ShufflePosition > 0 : Folder.HasOtherImages();

        private bool ShowNext() => Shuffle ? NextShuffled() : ChangeInFolder(Folder.NextImage);

        private bool ShowPrevious() => Shuffle ? PrevShuffled() : ChangeInFolder(Folder.PrevImage);

        private bool ShowRandom() => Shuffle ? NextShuffled() : ChangeInFolder(Folder.RandomImage);

        private bool ChangeInFolder(System.Action navigate)
        {
            var previous = Context.File;
            navigate();
            return Context.Image != null && Context.File != previous;
        }

        private bool NextShuffled()
        {
            if (!Folder.HasOtherImages())
                return false;

            // Shown them all
            if (ShufflePosition >= ShuffleOrder.Count)
                CreateShuffleOrder();

            // (skips any that fail to load)
            var candidates = ShuffleOrder.Skip(ShufflePosition).Take(MaxLoadAttempts).ToList();
            if (!Folder.ChangeToFirstLoadable(candidates))
            {
                ShufflePosition += candidates.Count;
                return false;
            }

            var current = Context.File;
            ShufflePosition =
                ShuffleOrder.FindIndex(ShufflePosition, f =>
                    string.Equals(f, current, StringComparison.OrdinalIgnoreCase)
                ) + 1;

            // Preload the next ones
            Folder.Preload([.. ShuffleOrder.Skip(ShufflePosition).Take(MaxLoadAttempts)]);
            return true;
        }

        private void ResetShuffleOrder()
        {
            ShuffleOrder.Clear();
            ShufflePosition = 0;
        }

        /// <summary>Goes back to the image shown before the current one (in the shuffle order).</summary>
        private bool PrevShuffled()
        {
            if (ShufflePosition <= 0)
                return false;

            var file = ShufflePosition >= 2 ? ShuffleOrder[ShufflePosition - 2] : ShuffleStart;
            if (!Folder.ChangeToFirstLoadable([file]))
                return false;

            ShufflePosition--;
            return true;
        }

        /// <summary>Shuffles the images in the folder (except the current one).</summary>
        private void CreateShuffleOrder()
        {
            ShuffleOrder.Clear();
            var current = Context.File;
            ShuffleStart = current;
            foreach (var file in Folder.FolderContents)
            {
                if (!string.Equals(file, current, StringComparison.OrdinalIgnoreCase))
                    ShuffleOrder.Add(file);
            }
            for (int i = ShuffleOrder.Count - 1; i > 0; i--)
            {
                int j = rnd.Next(i + 1);
                (ShuffleOrder[i], ShuffleOrder[j]) = (ShuffleOrder[j], ShuffleOrder[i]);
            }
            ShufflePosition = 0;
        }

        public override void OnChangeImage()
        {
            if (!Active)
                return;

            FitToScreen();
            TimeRemaining = Interval;

            // User used the next/prev/random image action - show it straight away
            if (!Advancing)
            {
                Transition.Stop();
                StartShowing(0);
            }
        }

        public override void OnResetImage()
        {
            if (Active)
                FitToScreen();
        }

        /// <summary>Shrinks the image to fit on the screen (if needed) and centers it.</summary>
        private void FitToScreen()
        {
            FittedRotation = Transform.Rotation;
            var size = Transform.ZoomedSize();
            var overlay = WindowManager.Overlay;
            var bounds = overlay is { IsFullscreen: true }
                ? overlay.Bounds
                : MonitorUtils.GetCurrentBounds(
                    WindowManager.NextWindowPos + new Vector2i((int)size.X / 2, (int)size.Y / 2)
                );
            if (bounds.Width <= 0 || bounds.Height <= 0)
                return;

            if (size.X > bounds.Width || size.Y > bounds.Height)
            {
                var realSize = Transform.RealSize();
                var smoothZoomPending = WindowManager.SmoothZoomPending;
                Transform.Zoom(
                    Math.Min((float)bounds.Width / realSize.X, (float)bounds.Height / realSize.Y),
                    ZoomAnchorOption.Center
                );
                WindowManager.SmoothZoomPending |= smoothZoomPending;
                Transform.AutomaticallyZoomed = true;
            }
            WindowManager.CenterWithin(bounds, Transform.ZoomedSize());
        }

        #endregion

        #region Input

        private void OnActionStarting(Action? action)
        {
            if (!Active || action == Action.ToggleSlideshow)
                return;

            // Reset the time a bit after doing an action
            TimeRemaining = Math.Max(TimeRemaining, Math.Min(Interval, 5000));
        }

        /// <summary>Intercept certain actions while in slideshow mode (close stops the slideshow and next/prev/random advances it).</summary>
        private bool InterceptAction(Action action)
        {
            if (!Active)
                return false;
            switch (action)
            {
                case Action.Close:
                    Stop();
                    return true;
                case Action.NextImage:
                    if (Folder.HasOtherImages())
                        Advance(ShowNext, byUser: true);
                    return true;
                case Action.PrevImage:
                    if (HasPrevious)
                        Advance(ShowPrevious, byUser: true);
                    return true;
                case Action.RandomImage:
                    Advance(ShowRandom, byUser: true);
                    return true;
                default:
                    return false;
            }
        }

        #endregion
    }
}
