using System;
using System.Collections.Generic;
using SFML.System;
using SFML.Window;
using vimage.Common;
using vimage.Core;
using Action = vimage.Common.Action;

namespace vimage.Input
{
    /// <summary>
    /// Runs actions based on mouse/keyboard input.
    /// What each action does is registered by the modules.
    /// </summary>
    internal sealed class InputHandler(ViewerContext context) : Module(context)
    {
        public readonly Controls Controls = new(context.Config, context.Actions);

        public Vector2i MousePos = new();

        /// <summary>If true will ignore all input except for actions that can be used when locked.</summary>
        public bool Locked = false;

        /// <summary>If true will use the fast speed for zooming, moving and adjusting transparency.</summary>
        public bool ZoomFaster = false;

        /// <summary>If true; prevents an action on release (because one already happened while the key/button was down).</summary>
        private bool BlockRelease = false;

        /// <summary>The modifier being held that can prevent other actions on release (ie: cropping).</summary>
        private ModifierHandler? HeldBlocker;

        private readonly HashSet<ControlInput> HeldInputs = [];

        /// <summary>Inputs that were held down when the window lost focus (so their release shouldn't do anything).</summary>
        private readonly HashSet<ControlInput> InterruptedInputs = [];

        public override void Setup()
        {
            AddModifier(Action.ZoomFaster, held => ZoomFaster = held);

            Window.MouseButtonPressed += OnMouseDown;
            Window.MouseButtonReleased += OnMouseUp;
            Window.MouseWheelScrolled += OnMouseWheelScrolled;
            Window.MouseMoved += OnMouseMoved;
            Window.KeyReleased += OnKeyUp;
            Window.KeyPressed += OnKeyDown;
            Window.LostFocus += OnLostFocus;
        }

        public override void OnConfigReloaded() => Controls.Update(Config);

        /// <summary>Handles mouse button and wheel input from another window too (ie: the overlay window).</summary>
        public void AttachWindow(SFML.Graphics.RenderWindow window)
        {
            window.MouseButtonPressed += OnMouseDown;
            window.MouseButtonReleased += OnMouseUp;
            window.MouseWheelScrolled += OnMouseWheelScrolled;

            // Keep the mouse position relative to the main window (for dragging while in fullscreen)
            window.MouseMoved += (_, _) => MousePos = Mouse.GetPosition(Window);
        }

        private void OnMouseMoved(object? sender, MouseMoveEventArgs e)
        {
            MousePos = new Vector2i(e.Position.X, e.Position.Y);
        }

        private void OnMouseWheelScrolled(object? sender, MouseWheelScrollEventArgs e)
        {
            if (Locked)
                return;

            var dir = e.Delta > 0 ? MouseWheel.ScrollUp : MouseWheel.ScrollDown;

            var (a, isKeyCombo) = Controls.GetActionFromInput(new MouseWheelInput(dir));
            if (a == null)
                return;

            if (a is CustomAction customAction)
            {
                Context.Actions.DoCustomAction(customAction.Value);
                return;
            }
            if (a is not ActionEnum action)
                return;

            Context.Actions.DoAction(action.Value);
            BlockRelease = isKeyCombo;
        }

        private void OnMouseDown(object? sender, MouseButtonEventArgs e)
        {
            ControlDown(new MouseInput(e.Button));
        }

        private void OnMouseUp(object? sender, MouseButtonEventArgs e)
        {
            ControlUp(new MouseInput(e.Button));
            BlockRelease = false;
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            ControlDown(new KeyInput(e.Code));
        }

        private void OnKeyUp(object? sender, KeyEventArgs e)
        {
            ControlUp(new KeyInput(e.Code));
            BlockRelease = false;
        }

        /// <summary>Reset held-down states to prevent them getting stuck.</summary>
        private void OnLostFocus(object? sender, EventArgs e)
        {
            foreach (var modifier in Context.Actions.Modifiers.Values)
                modifier.Cancel();
            BlockRelease = false;
            HeldBlocker = null;

            InterruptedInputs.UnionWith(HeldInputs);
            HeldInputs.Clear();
        }

        private void ControlUp(ControlInput value)
        {
            HeldInputs.Remove(value);
            var interrupted = InterruptedInputs.Remove(value);

            var modifiers = Controls.GetModifiersFromInput(value);
            foreach (var modifier in modifiers)
                modifier.End();

            var blocked = CheckReleaseBlocked(modifiers);

            var (a, _) = Controls.GetActionFromInput(value);
            if (a == null)
                return;

            // Prevent action if something blocked it or the window lost focus since control down
            if (blocked || interrupted)
                return;

            if (a is CustomAction customAction)
            {
                Context.Actions.DoCustomAction(customAction.Value);
                return;
            }
            if (a is not ActionEnum action)
                return;

            // Prevent action if locked (unless it can be used when locked, ie: unlocking)
            if (
                Locked
                && !(
                    Context.Actions.Registered.TryGetValue(action.Value, out var handler)
                    && handler.WhenLocked
                )
            )
                return;

            Context.Actions.DoAction(action.Value);
        }

        /// <summary>Whether to prevent an action on release.</summary>
        private bool CheckReleaseBlocked(List<ModifierHandler> released)
        {
            if (HeldBlocker is not { } blocker)
                return BlockRelease;

            // A different key/button was released
            if (!released.Contains(blocker))
                return true;

            HeldBlocker = null;
            return BlockRelease || blocker.BlocksRelease?.Invoke() == true;
        }

        private void ControlDown(ControlInput value)
        {
            _ = HeldInputs.Add(value);
            _ = InterruptedInputs.Remove(value); // could have been released while the window wasn't focused

            if (Locked)
                return;

            var modifiers = Controls.GetModifiersFromInput(value);
            if (modifiers.Count > 0)
            {
                foreach (var modifier in modifiers)
                    modifier.Start();
                HeldBlocker = modifiers.Find(m => m.BlocksRelease != null) ?? HeldBlocker;
                return;
            }

            var (a, _) = Controls.GetActionFromInput(value, true);
            if (a == null)
                return;

            if (a is not ActionEnum action)
                return;

            Context.Actions.DoAction(action.Value);
            BlockRelease = true;
        }
    }
}
