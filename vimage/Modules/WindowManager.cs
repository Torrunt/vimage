using SFML.Graphics;
using SFML.System;
using SFML.Window;
using vimage.Display;
using vimage.Utils;

namespace vimage.Modules
{
    /// <summary>Window management: position, size, always on top, click-through, etc.</summary>
    internal sealed class WindowManager(ImageViewer viewer)
    {
        /// <summary>
        /// Instead of setting the Window Position directly when the image is going to be Updated, this is set.
        /// This prevents the old image being shown at the new image location for a split-second before the new image is loaded.
        /// </summary>
        public Vector2i NextWindowPos = new();
        public Vector2u NextWindowSize = new();

        public bool ShowTitleBar = false;
        public bool Locked = false;
        public bool AlwaysOnTop = false;
        private bool AlwaysOnTopForced = false;

        /// <summary>
        /// If true will turn AlwaysOnTop mode on next update if the window height >= monitor height and window width is less than monitor width.
        /// If the window is wider and taller than the monitor it will automatically be above the task bar anyway.
        /// </summary>
        public bool ForceAlwaysOnTopNextTick = false;
        public bool ClickThroughAble = false;

        private RenderWindow Window => viewer.Window;

        /// <summary>Where to position the window when first opening an image.</summary>
        public Vector2i GetInitialPosition(Vector2i mousePos)
        {
            var transform = viewer.Transform;
            var config = viewer.Config;

            // Position window at mouse position?
            var winPos = mousePos;
            var bounds = ImageViewerUtils.GetCurrentBounds(winPos);
            if (
                config.PositionLargeWideImagesInCorner
                && transform.RealSize().X > transform.RealSize().Y
                && transform.ZoomedSize().X >= bounds.Width
            )
            {
                winPos = new Vector2i(bounds.Left, bounds.Top);
            }
            else if (config.OpenAtMousePosition)
            {
                // At Mouse Position
                winPos = new Vector2i(
                    mousePos.X - (int)(NextWindowSize.X / 2),
                    mousePos.Y - (int)(NextWindowSize.Y / 2)
                );
                if (!transform.FitToMonitorHeightForced)
                {
                    if (winPos.Y < bounds.Top)
                        winPos.Y = 0;
                    else if (winPos.Y + NextWindowSize.Y > bounds.Height)
                        winPos.Y = bounds.Height - (int)NextWindowSize.Y;
                }
                else
                    winPos.Y = bounds.Top;

                if (winPos.X < bounds.Left)
                    winPos.X = bounds.Left;
                else if (winPos.X + NextWindowSize.X > bounds.Left + bounds.Width)
                    winPos.X = bounds.Left + bounds.Width - (int)NextWindowSize.X;
            }
            else
            {
                winPos = ImageViewerUtils.GetCenterPosition(transform.ZoomedSize(), bounds);
            }
            return winPos;
        }

        /// <summary>Centers the window within the bounds.</summary>
        /// <param name="contentSize">Size of the image on screen (used to work out the center).</param>
        public void CenterWithin(IntRect bounds, Vector2f contentSize)
        {
            NextWindowPos = new Vector2i(
                NextWindowSize.X >= bounds.Width - 2
                    ? bounds.Left
                    : bounds.Left + (bounds.Width / 2) - ((int)contentSize.X / 2),
                NextWindowSize.Y >= bounds.Height - 2
                    ? bounds.Top
                    : bounds.Top + (bounds.Height / 2) - ((int)contentSize.Y / 2)
            );
        }

        /// <summary>Moves the window to follow the mouse while dragging (called every tick).</summary>
        public void UpdateDrag()
        {
            var input = viewer.Input;

            NextWindowPos = new Vector2i(
                Mouse.GetPosition().X - input.DragPos.X,
                Mouse.GetPosition().Y - input.DragPos.Y
            );
            if (input.DragLimitToBoundsMod)
            {
                // limit to monitor bounds
                var currentBounds = ImageViewerUtils.GetCurrentBounds(Mouse.GetPosition());
                var left = currentBounds.Left;
                var top = currentBounds.Top;
                var right = left + currentBounds.Width - (int)Window.Size.X;
                var bottom = currentBounds.Top + currentBounds.Height - (int)Window.Size.Y;

                if (Window.Size.X > currentBounds.Width)
                {
                    if (NextWindowPos.X > left)
                        NextWindowPos.X = left;
                    else if (NextWindowPos.X < right)
                        NextWindowPos.X = right;
                }
                else if (NextWindowPos.X < left)
                    NextWindowPos.X = left;
                else if (NextWindowPos.X > right)
                    NextWindowPos.X = right;

                if (Window.Size.Y > currentBounds.Height)
                {
                    if (NextWindowPos.Y > top)
                        NextWindowPos.Y = top;
                    else if (NextWindowPos.Y < bottom)
                        NextWindowPos.Y = bottom;
                }
                else if (NextWindowPos.Y < top)
                    NextWindowPos.Y = top;
                else if (NextWindowPos.Y > bottom)
                    NextWindowPos.Y = bottom;
            }
            Window.Position = ShowTitleBar
                ? NextWindowPos - DWM.GetTitleBarDifference(Window.NativeHandle)
                : NextWindowPos;
        }

        /// <summary>Moves the window by the given amount immediately.</summary>
        public void Move(int x, int y)
        {
            NextWindowPos.X += x;
            NextWindowPos.Y += y;
            Window.Position = NextWindowPos;
        }

        public bool ToggleLock(int val = -1)
        {
            Locked = val == -1 ? !Locked : val == 1;
            viewer.Input.Dragging = false;

            return Locked;
        }

        public bool ToggleAlwaysOnTop(int val = -1)
        {
            if (val != -1 && AlwaysOnTop == (val == 1))
                return AlwaysOnTop;

            AlwaysOnTop = val == -1 ? !AlwaysOnTop : val == 1;
            AlwaysOnTopForced = false;
            DWM.SetAlwaysOnTop(Window.NativeHandle, AlwaysOnTop);

            return AlwaysOnTop;
        }

        public void ForceAlwaysOnTop()
        {
            ForceAlwaysOnTopNextTick = false;
            AlwaysOnTop = true;
            AlwaysOnTopForced = true;
            DWM.SetAlwaysOnTop(Window.NativeHandle);
        }

        /// <summary>Turns Always On Top off if it was forced.</summary>
        public void UnforceAlwaysOnTop()
        {
            ForceAlwaysOnTopNextTick = false;

            if (!AlwaysOnTopForced)
                return;

            AlwaysOnTop = false;
            AlwaysOnTopForced = false;
            DWM.SetAlwaysOnTop(Window.NativeHandle, false);
        }

        public void ForceAlwaysOnTopCheck(IntRect bounds, IntRect workingArea)
        {
            if (
                NextWindowSize.Y >= bounds.Height
                && NextWindowSize.X < bounds.Width
                && (
                    (
                        bounds.Height != workingArea.Height
                        && (
                            NextWindowPos.Y + NextWindowSize.Y
                                >= workingArea.Top + workingArea.Height
                            || NextWindowPos.Y <= workingArea.Top
                        )
                    )
                    || (
                        bounds.Width != workingArea.Width
                        && (
                            NextWindowPos.X <= workingArea.Left
                            || NextWindowPos.X + NextWindowSize.X
                                >= workingArea.Left + workingArea.Width
                        )
                    )
                )
            )
                ForceAlwaysOnTopNextTick = true;
        }

        public bool ToggleClickThroughAble(int val = -1)
        {
            if (val != -1 && ClickThroughAble == (val == 1))
                return ClickThroughAble;

            ClickThroughAble = val == -1 ? !ClickThroughAble : val == 1;
            DWM.SetClickThroughAble(Window.NativeHandle, ClickThroughAble);

            return ClickThroughAble;
        }

        public bool ToggleTitleBar(int val = -1)
        {
            if (val != -1 && ShowTitleBar == (val == 1))
                return ShowTitleBar;

            var diff = ShowTitleBar
                ? DWM.GetTitleBarDifference(Window.NativeHandle)
                : new Vector2i();

            ShowTitleBar = val == -1 ? !ShowTitleBar : val == 1;

            DWM.TitleBarSetVisible(Window, ShowTitleBar);
            if (ShowTitleBar)
            {
                Window.Position -= DWM.GetTitleBarDifference(Window.NativeHandle);
                viewer.Transform.Zoom(viewer.Transform.CurrentZoom, true);
            }
            else
            {
                NextWindowPos = Window.Position + diff;
                viewer.Updated = true;
            }

            return ShowTitleBar;
        }

        public bool ToggleTaskBarIconVisible(int val = -1)
        {
            bool visible = val == -1 ? !DWM.TaskbarIconVisible : (val == 1);
            if (val != -1 && DWM.TaskbarIconVisible == visible)
                return visible;
            DWM.TaskBarIconSetVisible(Window.NativeHandle, visible);
            return visible;
        }
    }
}
