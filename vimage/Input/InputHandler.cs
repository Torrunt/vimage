using System;
using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage.Input
{
    /// <summary>Mouse/keyboard events and held-down modifier states.</summary>
    internal sealed class InputHandler(ImageViewer viewer)
    {
        public Controls Controls = new(viewer.Config);

        public bool Dragging = false;
        public Vector2i DragPos = new();
        public Vector2i MousePos = new();
        public bool DragLimitToBoundsMod = false;
        public bool ZoomAlt = false;
        public bool ZoomFaster = false;

        /// <summary>If true will resize based on working area instead of bounds (ie: screen area minus task bar).</summary>
        public bool FitToMonitorAlt = false;

        private Action LastAction = Action.None;

        public void Attach(RenderWindow window)
        {
            window.MouseButtonPressed += OnMouseDown;
            window.MouseButtonReleased += OnMouseUp;
            window.MouseWheelScrolled += OnMouseWheelScrolled;
            window.MouseMoved += OnMouseMoved;
            window.KeyReleased += OnKeyUp;
            window.KeyPressed += OnKeyDown;
            window.LostFocus += OnLostFocus;
        }

        private void OnMouseMoved(object? sender, MouseMoveEventArgs e)
        {
            MousePos = new Vector2i(e.Position.X, e.Position.Y);

            if (Dragging)
                viewer.WindowManager.UnforceAlwaysOnTop();
        }

        private void OnMouseWheelScrolled(object? sender, MouseWheelScrollEventArgs e)
        {
            if (viewer.WindowManager.Locked)
                return;

            var dir = e.Delta > 0 ? MouseWheel.ScrollUp : MouseWheel.ScrollDown;

            var (a, isKeyCombo) = Controls.GetActionFromInput(new MouseWheelInput(dir));
            if (a == null)
                return;

            if (a is CustomAction customAction)
            {
                viewer.Actions.DoCustomAction(customAction.Value);
                return;
            }
            if (a is not ActionEnum action)
                return;

            viewer.Actions.DoAction(action.Value);
            LastAction = isKeyCombo ? action.Value : Action.None;
        }

        private void OnMouseDown(object? sender, MouseButtonEventArgs e)
        {
            ControlDown(new MouseInput(e.Button));
        }

        private void OnMouseUp(object? sender, MouseButtonEventArgs e)
        {
            ControlUp(new MouseInput(e.Button));
            LastAction = Action.None;
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            ControlDown(new KeyInput(e.Code));
        }

        private void OnKeyUp(object? sender, KeyEventArgs e)
        {
            ControlUp(new KeyInput(e.Code));
            LastAction = Action.None;
        }

        /// <summary>Reset held-down states to prevent them getting stuck.</summary>
        private void OnLostFocus(object? sender, EventArgs e)
        {
            Dragging = false;
            ZoomFaster = false;
            ZoomAlt = false;
            DragLimitToBoundsMod = false;
            FitToMonitorAlt = false;
            if (viewer.Crop.Cropping)
            {
                viewer.Crop.Cropping = false;
                viewer.Redraw();
            }
            LastAction = Action.None;
        }

        private void ControlUp(ControlInput value)
        {
            var modifiers = Controls.GetModifierActionsFromInput(value);
            if (modifiers.Count > 0)
            {
                foreach (var m in modifiers)
                {
                    switch (m)
                    {
                        case Action.Drag:
                            Dragging = false;
                            break;
                        case Action.ZoomFaster:
                            ZoomFaster = false;
                            break;
                        case Action.ZoomAlt:
                            ZoomAlt = false;
                            break;
                        case Action.DragLimitToMonitorBounds:
                            DragLimitToBoundsMod = false;
                            break;
                        case Action.FitToMonitorAlt:
                            FitToMonitorAlt = false;
                            break;
                        case Action.Crop:
                            if (viewer.Crop.Cropping)
                                viewer.Crop.CropEnd();
                            break;
                    }
                }
            }

            var (a, _) = Controls.GetActionFromInput(value);
            if (a == null)
                return;

            // Prevent action from triggering on control up if an action just happened on control down
            if (LastAction != Action.None)
                return;

            if (a is CustomAction customAction)
            {
                viewer.Actions.DoCustomAction(customAction.Value);
                return;
            }
            if (a is not ActionEnum action)
                return;

            // Prevent action if locked (unless unlocking or opening context menu)
            if (
                viewer.WindowManager.Locked
                && !(action.Value == Action.ToggleLock || action.Value == Action.OpenContextMenu)
            )
                return;

            viewer.Actions.DoAction(action.Value);
        }

        private void ControlDown(ControlInput value)
        {
            if (viewer.WindowManager.Locked)
                return;

            var modifiers = Controls.GetModifierActionsFromInput(value);
            if (modifiers.Count > 0)
            {
                foreach (var m in modifiers)
                {
                    switch (m)
                    {
                        case Action.Drag:
                            if (!Dragging)
                                DragPos = MousePos;
                            Dragging = true;
                            break;
                        case Action.ZoomFaster:
                            ZoomFaster = true;
                            break;
                        case Action.ZoomAlt:
                            ZoomAlt = true;
                            break;
                        case Action.DragLimitToMonitorBounds:
                            DragLimitToBoundsMod = true;
                            break;
                        case Action.FitToMonitorAlt:
                            FitToMonitorAlt = true;
                            break;
                        case Action.Crop:
                            if (viewer.Crop.Cropping)
                                break;
                            viewer.Crop.CropStart();
                            LastAction = Action.Crop;
                            break;
                    }
                }
                return;
            }

            var (a, _) = Controls.GetActionFromInput(value, true);
            if (a == null)
                return;

            if (a is not ActionEnum action)
                return;

            viewer.Actions.DoAction(action.Value);
            LastAction = action.Value;
        }
    }
}
