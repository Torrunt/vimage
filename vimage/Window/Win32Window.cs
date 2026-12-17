using System;
using System.Runtime.InteropServices;
using SFML.Graphics;
using SFML.System;

namespace vimage.Window
{
    /// <summary>Win32 functions for changing the style and position of a window.</summary>
    internal static partial class Win32Window
    {
        // Make Window Background Transparent
        [DllImport("dwmapi.dll")]
        private static extern void DwmEnableBlurBehindWindow(
            IntPtr hwnd,
            ref DWM_BLURBEHIND blurBehind
        );

        [LibraryImport("gdi32.dll")]
        private static partial IntPtr CreateRectRgn(
            int nLeftRect,
            int nTopRect,
            int nRightRect,
            int nBottomRect
        );

        [Flags]
        private enum DWM_BB
        {
            Enable = 1,
            BlurRegion = 2,
            TransitionOnMaximized = 4,
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct DWM_BLURBEHIND
        {
            public DWM_BB dwFlags;
            public bool fEnable;
            public IntPtr hRgnBlur;
            public bool fTransitionOnMaximized;
        }

        /// <summary>Enables transparency for the specified window.</summary>
        public static void EnableTransparency(IntPtr hWnd)
        {
            var bb = new DWM_BLURBEHIND
            {
                dwFlags = DWM_BB.Enable | DWM_BB.BlurRegion,
                fEnable = true,
                hRgnBlur = CreateRectRgn(0, 0, -1, -1),
            };
            DwmEnableBlurBehindWindow(hWnd, ref bb);
        }

        // Show/Hide in Taskbar
        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static partial nint GetWindowLongPtr(nint hWnd, int nIndex);

        [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static partial nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

        private const int GWL_EX_STYLE = -20;
        private const uint WS_EX_APPWINDOW = 0x00040000,
            WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        private const int SW_HIDE = 0x00;
        private const int SW_SHOW = 0x05;

        public static void TaskBarIconSetVisible(IntPtr hWnd, bool visible)
        {
            bool isOlderThanWindows8 = Environment.OSVersion.Version < new Version(6, 2);

            if (visible)
            {
                _ = SetWindowLongPtr(
                    hWnd,
                    GWL_EX_STYLE,
                    new nint(
                        GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64()
                            & ~WS_EX_TOOLWINDOW
                            & ~WS_EX_APPWINDOW
                    )
                );
            }
            else
            {
                if (isOlderThanWindows8)
                    _ = ShowWindow(hWnd, SW_HIDE); // Makes hiding possible in Windows Vista/7
                _ = SetWindowLongPtr(
                    hWnd,
                    GWL_EX_STYLE,
                    new nint(
                        (GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64() | WS_EX_TOOLWINDOW)
                            & ~WS_EX_APPWINDOW
                    )
                ); // Hiding TaskBar-Icon
                if (isOlderThanWindows8)
                    _ = ShowWindow(hWnd, SW_SHOW); // Makes hiding possible in Windows Vista/7
            }
        }

        // Toggle Borderless / Title bar
        private const int GWL_STYLE = -16;
        public const uint WS_CAPTION = 0x00C00000,
            WS_SYSMENU = 0x00080000,
            WS_POPUP = 0x80000000;
        private const uint SWP_FRAMECHANGED = 0x0020;

        public static void TitleBarSetVisible(RenderWindow window, bool visible)
        {
            _ = visible
                ? SetWindowLongPtr(
                    window.NativeHandle,
                    GWL_STYLE,
                    new nint(
                        GetWindowLongPtr(window.NativeHandle, GWL_STYLE).ToInt64()
                            | WS_CAPTION
                            | WS_SYSMENU
                    )
                )
                : SetWindowLongPtr(
                    window.NativeHandle,
                    GWL_STYLE,
                    new nint(
                        GetWindowLongPtr(window.NativeHandle, GWL_STYLE).ToInt64() & ~WS_CAPTION
                    )
                );

            _ = SetWindowPos(
                window.NativeHandle,
                new IntPtr(0),
                window.Position.X,
                window.Position.Y,
                (int)window.Size.X,
                (int)window.Size.Y,
                SWP_FRAMECHANGED
            );
        }

        public static void PreventExlusiveFullscreen(RenderWindow window)
        {
            _ = SetWindowLongPtr(
                window.NativeHandle,
                GWL_STYLE,
                new nint(GetWindowLongPtr(window.NativeHandle, GWL_STYLE).ToInt64() & ~WS_POPUP)
            );
        }

        // Window/Client Rect/Pos - used for Title Bar support
        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        public struct Point
        {
            public int x;
            public int y;
        }

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetClientRect(IntPtr hWnd, out RECT lpRect);

        public static RECT GetClientRect(IntPtr hWnd)
        {
            _ = GetClientRect(hWnd, out RECT result);
            return result;
        }

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        public static RECT GetWindowRect(IntPtr hWnd)
        {
            _ = GetWindowRect(hWnd, out RECT result);
            return result;
        }

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool ClientToScreen(IntPtr hWnd, ref Point lpPoint);

        public static Vector2i ClientToScreen(IntPtr hWnd, int x, int y)
        {
            var result = new Point() { x = x, y = y };
            _ = ClientToScreen(hWnd, ref result);
            return new Vector2i(result.x, result.y);
        }

        public static Vector2i GetWindowClientPos(IntPtr hWnd)
        {
            var rect = GetClientRect(hWnd);
            return ClientToScreen(hWnd, rect.Left, rect.Top);
        }

        public static Vector2i GetTitleBarDifference(IntPtr hWnd)
        {
            var rect = GetWindowRect(hWnd);
            var cp = GetWindowClientPos(hWnd);
            return new Vector2i(cp.X - rect.Left, cp.Y - rect.Top);
        }

        // Make Window Always On Top
        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int X,
            int Y,
            int cx,
            int cy,
            uint uFlags
        );

        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOZORDER = 0x0004;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint TOPMOST_FLAGS = SWP_NOMOVE | SWP_NOSIZE;

        [LibraryImport("dwmapi.dll")]
        private static partial int DwmFlush();

        /// <summary>
        /// Sets the window's position and size in a single call,
        /// so the window doesn't visibly resize and move in two separate steps.
        /// </summary>
        public static void SetWindowBounds(
            RenderWindow window,
            Vector2i position,
            Vector2u clientSize
        )
        {
            var hWnd = window.NativeHandle;
            var windowRect = GetWindowRect(hWnd);
            var clientRect = GetClientRect(hWnd);
            int frameW = windowRect.Right - windowRect.Left - (clientRect.Right - clientRect.Left);
            int frameH = windowRect.Bottom - windowRect.Top - (clientRect.Bottom - clientRect.Top);

            int width = (int)clientSize.X + frameW;
            int height = (int)clientSize.Y + frameH;

            if (
                windowRect.Left == position.X
                && windowRect.Top == position.Y
                && windowRect.Right - windowRect.Left == width
                && windowRect.Bottom - windowRect.Top == height
            )
                return;

            // Wait for DWM to finish composing a frame, so the move/resize and the next redraw happen in the same frame.
            // This reduces jitter when zooming around the center.
            _ = DwmFlush();
            _ = SetWindowPos(
                hWnd,
                IntPtr.Zero,
                position.X,
                position.Y,
                width,
                height,
                SWP_NOZORDER | SWP_NOACTIVATE
            );
            window.Size = clientSize;
        }

        public static void SetAlwaysOnTop(IntPtr hWnd, bool alwaysOnTop = true)
        {
            if (alwaysOnTop)
            {
                _ = SetWindowPos(hWnd, new IntPtr(-1), 0, 0, 0, 0, TOPMOST_FLAGS);
            }
            else
            {
                _ = SetWindowPos(hWnd, new IntPtr(1), 0, 0, 0, 0, TOPMOST_FLAGS);
                _ = SetWindowPos(hWnd, new IntPtr(0), 0, 0, 0, 0, TOPMOST_FLAGS);
            }
        }

        // Make Window Click-through-able
        private const uint WS_EX_TRANSPARENT = 0x00000020,
            WS_EX_LAYERED = 0x00080000;

        public static void SetClickThroughAble(IntPtr hWnd, bool canClickThrough = true)
        {
            _ = SetWindowLongPtr(
                hWnd,
                GWL_EX_STYLE,
                canClickThrough
                    ? new nint(
                        GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64()
                            | WS_EX_LAYERED
                            | WS_EX_TRANSPARENT
                    )
                    : new nint(
                        GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64()
                            & ~WS_EX_LAYERED
                            & ~WS_EX_TRANSPARENT
                    )
            );
        }
    }
}
