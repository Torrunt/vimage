using System;
using System.Collections.Generic;
using SFML.Graphics;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage.Core
{
    /// <summary>
    /// Base class for modules that add functionality to the image viewer.
    /// Modules register their own actions, modifiers and command line arguments in Setup,
    /// and can override the other methods to hook into the main loop.
    /// Any other modules they need are passed into their constructor.
    /// </summary>
    internal abstract class Module(ViewerContext context)
    {
        protected readonly ViewerContext Context = context;

        protected Config Config => Context.Config;
        protected RenderWindow Window => Context.Window;

        /// <summary>
        /// Called once after all the modules have been created. Register actions, modifiers and arguments here.
        /// </summary>
        public virtual void Setup() { }

        /// <summary>Called after the config file has been changed and reloaded.</summary>
        public virtual void OnConfigReloaded() { }

        /// <summary>Called after a new image has been loaded successfully.</summary>
        public virtual void OnChangeImage() { }

        /// <summary>Called when the image is being reset (undoing all state).</summary>
        public virtual void OnResetImage() { }

        /// <summary>Command line arguments that recreate the current state (used to open a duplicate window).</summary>
        public virtual IEnumerable<string> GetStateArguments() => [];

        /// <summary>Whether the main loop needs to keep updating (instead of waiting for input).</summary>
        public virtual bool NeedsTick => false;

        /// <summary>
        /// Milliseconds until the module next needs to update.
        /// Used instead of NeedsTick for things that happen at a set time (ie: the next frame of an animation)
        /// </summary>
        public virtual float? TimeUntilNextTick => null;

        /// <summary>Called every tick before the window is updated. Returns true if a redraw is needed.</summary>
        /// <param name="deltaTime">Milliseconds since the last tick.</param>
        public virtual bool Update(float deltaTime) => false;

        /// <summary>Called every tick after the window has been updated and redrawn.</summary>
        public virtual void LateUpdate() { }

        /// <summary>Draws on top of the image (using the image's view).</summary>
        /// <param name="target">The window the image is being drawn on (the main window or the overlay).</param>
        public virtual void Draw(IRenderTarget target) { }

        /// <summary>Registers what an action does.</summary>
        /// <param name="whileHeld">If true; will happen (repeatedly) while the key/button is down instead of on release.</param>
        /// <param name="whenLocked">If true; can still be used while the window is locked.</param>
        /// <param name="isChecked">If set; the action's context menu item will be ticked when this returns true.</param>
        /// <param name="needsFile">If true; the action's context menu item will be hidden when there is no file (ie: viewing a clipboard image).</param>
        protected void AddAction(
            Action action,
            System.Action run,
            bool whileHeld = false,
            bool whenLocked = false,
            Func<bool>? isChecked = null,
            bool needsFile = false
        ) =>
            Context.Actions.Register(
                action,
                new ActionHandler(run, whileHeld, whenLocked, isChecked, needsFile)
            );

        /// <summary>Registers an action that is active while its key/button is held down.</summary>
        /// <param name="cancel">Called instead of 'end' if the window loses focus (uses 'end' if not set).</param>
        /// <param name="blocksRelease">If set; checked on release to see if other actions on the same key/button should be prevented (others are always prevented while it's held).</param>
        protected void AddModifier(
            Action action,
            System.Action start,
            System.Action end,
            System.Action? cancel = null,
            Func<bool>? blocksRelease = null
        ) =>
            Context.Actions.RegisterModifier(
                action,
                new ModifierHandler(start, end, cancel ?? end, blocksRelease)
            );

        /// <summary>Registers an action that sets a value while its key/button is held down.</summary>
        protected void AddModifier(Action action, Action<bool> set) =>
            AddModifier(action, () => set(true), () => set(false));

        /// <summary>Registers a command line argument that has no value (eg: -next).</summary>
        protected void AddArgument(string name, System.Action run) =>
            Context.Arguments.Register(name, run);

        /// <summary>Registers a command line argument that takes a value (eg: -zoom 2). Ignored if the value isn't valid.</summary>
        protected void AddArgument<T>(string name, Action<T> apply)
            where T : IParsable<T> => Context.Arguments.Register(name, apply);

        /// <summary>
        /// Registers a command line argument that toggles something, or sets it if followed by 0 or 1 (eg: -flip 1).
        /// </summary>
        /// <param name="toggle">Takes -1 (toggle), 0 (off) or 1 (on) and returns the new value.</param>
        protected void AddToggleArgument(string name, Func<int, bool> toggle) =>
            Context.Arguments.RegisterToggle(name, toggle);
    }
}
