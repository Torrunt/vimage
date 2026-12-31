using System.Linq;
using SFML.Graphics;
using SFML.System;

namespace vimage.Window
{
    /// <summary>Helpers for finding monitors and positioning things within them.</summary>
    internal static class MonitorUtils
    {
        /// <summary> Returns the working area IntRect of the monitor the position is located on.</summary>
        public static IntRect GetCurrentWorkingArea(Vector2i pos)
        {
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                if (
                    pos.X < screen.Bounds.X
                    || pos.Y < screen.Bounds.Y
                    || pos.X > screen.Bounds.X + screen.Bounds.Width
                    || pos.Y > screen.Bounds.Y + screen.Bounds.Height
                )
                    continue;

                return new IntRect(
                    (screen.WorkingArea.X, screen.WorkingArea.Y),
                    (screen.WorkingArea.Width, screen.WorkingArea.Height)
                );
            }
            var firstScreen = System.Windows.Forms.Screen.AllScreens.ElementAt(0);

            return new IntRect(
                (firstScreen.WorkingArea.X, firstScreen.WorkingArea.Y),
                (firstScreen.WorkingArea.Width, firstScreen.WorkingArea.Height)
            );
        }

        /// <summary> Returns the bounds IntRect of the monitor the position is located on.</summary>
        public static IntRect GetCurrentBounds(Vector2i pos, bool returnBackupScreen = true)
        {
            var backupScreen = System.Windows.Forms.Screen.AllScreens.ElementAt(0);

            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                if (
                    pos.X < screen.Bounds.X
                    || pos.Y < screen.Bounds.Y
                    || pos.X > screen.Bounds.X + screen.Bounds.Width
                    || pos.Y > screen.Bounds.Y + screen.Bounds.Height
                )
                {
                    if (
                        (pos.X > screen.Bounds.X && screen.Bounds.X > backupScreen.Bounds.X)
                        || (pos.X < screen.Bounds.X && screen.Bounds.X < backupScreen.Bounds.X)
                        || (pos.Y > screen.Bounds.Y && screen.Bounds.Y > backupScreen.Bounds.Y)
                        || (pos.Y < screen.Bounds.Y && screen.Bounds.Y < backupScreen.Bounds.Y)
                    )
                        backupScreen = screen;
                    continue;
                }

                return new IntRect(
                    (screen.Bounds.X, screen.Bounds.Y),
                    (screen.Bounds.Width, screen.Bounds.Height)
                );
            }

            return returnBackupScreen
                ? new IntRect(
                    (backupScreen.Bounds.X, backupScreen.Bounds.Y),
                    (backupScreen.Bounds.Width, backupScreen.Bounds.Height)
                )
                : new IntRect();
        }

        /// <summary>Whether the rectangle overlaps the taskbar of any monitor.</summary>
        public static bool OverlapsTaskbar(IntRect rect)
        {
            var area = new System.Drawing.Rectangle(
                rect.Position.X,
                rect.Position.Y,
                rect.Size.X,
                rect.Size.Y
            );
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var onScreen = System.Drawing.Rectangle.Intersect(area, screen.Bounds);
                if (
                    onScreen.Width > 0
                    && onScreen.Height > 0
                    && !screen.WorkingArea.Contains(onScreen)
                )
                    return true;
            }
            return false;
        }

        /// <summary>Get the area covered by all the monitors the rectangle overlaps (or the closest monitor if none).</summary>
        public static IntRect GetBoundsOverlapping(IntRect rect)
        {
            int left = int.MaxValue,
                top = int.MaxValue,
                right = int.MinValue,
                bottom = int.MinValue;
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var b = screen.Bounds;
                if (
                    b.Right <= rect.Position.X
                    || b.Bottom <= rect.Position.Y
                    || b.Left >= rect.Position.X + rect.Size.X
                    || b.Top >= rect.Position.Y + rect.Size.Y
                )
                    continue;
                left = System.Math.Min(left, b.Left);
                top = System.Math.Min(top, b.Top);
                right = System.Math.Max(right, b.Right);
                bottom = System.Math.Max(bottom, b.Bottom);
            }

            if (left == int.MaxValue)
                return GetCurrentBounds(rect.Position + (rect.Size / 2));
            return new IntRect((left, top), (right - left, bottom - top));
        }

        public static Vector2i LimitToBounds(Vector2i pos, Vector2u size, IntRect bounds)
        {
            if (pos.X < bounds.Left)
                pos.X = bounds.Left;
            else if (pos.X > bounds.Left + bounds.Width - size.X)
                pos.X = bounds.Left + bounds.Width - (int)size.X;

            if (pos.Y < bounds.Top)
                pos.Y = bounds.Top;
            else if (pos.Y > bounds.Top + bounds.Height - size.Y)
                pos.Y = bounds.Top + bounds.Height - (int)size.Y;
            return pos;
        }

        /// <summary>Gets the position to center a rectangle of the given size within the given bounds.</summary>
        public static Vector2i GetCenterPosition(Vector2f size, IntRect bounds)
        {
            return new Vector2i(
                bounds.Left + (int)((bounds.Width - size.X) / 2),
                bounds.Top + (int)((bounds.Height - size.Y) / 2)
            );
        }
    }
}
