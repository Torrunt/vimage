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

            // Also make the window layered
            // Without this, transparent parts show as black on some NVIDIA setups
            // (when OpenGL present method is using DXGI Swapchain)
            _ = SetWindowLongPtr(
                hWnd,
                GWL_EX_STYLE,
                new nint(GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64() | WS_EX_LAYERED)
            );
            _ = SetLayeredWindowAttributes(hWnd, 0, 255, LWA_ALPHA);
        }

        // Blur Behind Window
        [StructLayout(LayoutKind.Sequential)]
        private struct ACCENT_POLICY
        {
            public int AccentState;
            public int AccentFlags;
            public uint GradientColor;
            public int AnimationId;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WINDOWCOMPOSITIONATTRIBDATA
        {
            public int Attrib;
            public IntPtr pvData;
            public int cbData;
        }

        [LibraryImport("user32.dll")]
        private static partial int SetWindowCompositionAttribute(
            IntPtr hWnd,
            ref WINDOWCOMPOSITIONATTRIBDATA data
        );

        private const int WCA_ACCENT_POLICY = 19;
        private const int ACCENT_DISABLED = 0;
        private const int ACCENT_ENABLE_BLURBEHIND = 3;

        /// <summary>Blurs (or stops blurring) whatever is behind the transparent parts of the window.</summary>
        public static unsafe void SetBlurBehind(IntPtr hWnd, bool enabled)
        {
            var accent = new ACCENT_POLICY
            {
                AccentState = enabled ? ACCENT_ENABLE_BLURBEHIND : ACCENT_DISABLED,
            };
            var data = new WINDOWCOMPOSITIONATTRIBDATA
            {
                Attrib = WCA_ACCENT_POLICY,
                pvData = (IntPtr)(&accent),
                cbData = sizeof(ACCENT_POLICY),
            };
            _ = SetWindowCompositionAttribute(hWnd, ref data);

            // Make sure the window still supports transparency
            if (!enabled)
                EnableTransparency(hWnd);
        }

        // Show/Hide in Taskbar
        [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
        private static partial nint GetWindowLongPtr(nint hWnd, int nIndex);

        [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
        private static partial nint SetWindowLongPtr(nint hWnd, int nIndex, nint dwNewLong);

        private const int GWL_EX_STYLE = -20;
        private const uint WS_EX_APPWINDOW = 0x00040000,
            WS_EX_TOOLWINDOW = 0x00000080,
            WS_EX_TOPMOST = 0x00000008;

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

        /// <summary>Waits until the desktop compositor has finished composing its next frame.</summary>
        public static void WaitForComposition() => _ = DwmFlush();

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

        [LibraryImport("user32.dll")]
        private static partial IntPtr GetForegroundWindow();

        [LibraryImport("user32.dll")]
        private static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

        /// <summary>Whether one of vimage's windows (image or context menu) is focused.</summary>
        public static bool? IsForegroundProcess(IntPtr hWnd)
        {
            var foreground = GetForegroundWindow();
            if (foreground == hWnd)
                return true;
            if (foreground == IntPtr.Zero)
                return null;
            GetWindowThreadProcessId(foreground, out var processId);
            return processId == Environment.ProcessId;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern unsafe int GetClassNameW(IntPtr hWnd, char* className, int maxCount);

        [LibraryImport(
            "user32.dll",
            EntryPoint = "SetPropW",
            StringMarshalling = StringMarshalling.Utf16
        )]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetProp(IntPtr hWnd, string name, IntPtr data);

        [LibraryImport(
            "user32.dll",
            EntryPoint = "RemovePropW",
            StringMarshalling = StringMarshalling.Utf16
        )]
        private static partial IntPtr RemoveProp(IntPtr hWnd, string name);

        /// <summary>
        /// Whether Windows treats the window as fullscreen when it covers the whole monitor.
        /// This affects whether the taskbar is shown above or below the window.
        /// </summary>
        public static void SetTreatedAsFullscreen(IntPtr hWnd, bool enabled)
        {
            const string property = "NonRudeHWND";
            if (enabled)
                RemoveProp(hWnd, property);
            else
                SetProp(hWnd, property, 1);
        }

        /// <summary>Whether the taskbar (of any monitor) is above the window in the z-order.</summary>
        public static unsafe bool IsBelowTaskbar(IntPtr hWnd)
        {
            const int maxLength = 32;
            var buffer = stackalloc char[maxLength];
            var above = GetWindow(hWnd, GW_HWNDPREV);
            while (above != IntPtr.Zero)
            {
                var className = new ReadOnlySpan<char>(
                    buffer,
                    GetClassNameW(above, buffer, maxLength)
                );
                if (className is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd")
                    return true;
                above = GetWindow(above, GW_HWNDPREV);
            }
            return false;
        }

        /// <summary>Makes the window show above all other windows, or puts it back.</summary>
        public static void SetAlwaysOnTop(IntPtr hWnd, bool alwaysOnTop = true)
        {
            const uint flags = TOPMOST_FLAGS | SWP_NOACTIVATE;
            SetWindowPos(hWnd, new IntPtr(alwaysOnTop ? -1 : -2), 0, 0, 0, 0, flags);
            if (alwaysOnTop)
                return;

            // Don't cover the window that was just switched to
            // (going behind an always-on-top window would make this always-on-top again)
            var foreground = GetForegroundWindow();
            if (
                foreground != IntPtr.Zero
                && foreground != hWnd
                && GetWindow(foreground, GW_OWNER) != hWnd
                && (GetWindowLongPtr(foreground, GWL_EX_STYLE).ToInt64() & WS_EX_TOPMOST) == 0
            )
                SetWindowPos(hWnd, foreground, 0, 0, 0, 0, flags);
        }

        // Make Window Click-through-able
        private const uint WS_EX_TRANSPARENT = 0x00000020,
            WS_EX_LAYERED = 0x00080000;

        /// <summary>
        /// Lets clicks pass through the window.
        /// Doesn't touch WS_EX_LAYERED (set by <see cref="EnableTransparency"/>), since removing it breaks transparency.
        /// </summary>
        public static void SetClickThroughAble(IntPtr hWnd, bool canClickThrough = true)
        {
            var exStyle = GetWindowLongPtr(hWnd, GWL_EX_STYLE).ToInt64();
            _ = SetWindowLongPtr(
                hWnd,
                GWL_EX_STYLE,
                new nint(
                    canClickThrough ? exStyle | WS_EX_TRANSPARENT : exStyle & ~WS_EX_TRANSPARENT
                )
            );
        }

        // Overlay Window
        [StructLayout(LayoutKind.Sequential)]
        private struct WNDCLASSEX
        {
            public uint cbSize;
            public uint style;
            public IntPtr lpfnWndProc;
            public int cbClsExtra;
            public int cbWndExtra;
            public IntPtr hInstance;
            public IntPtr hIcon;
            public IntPtr hCursor;
            public IntPtr hbrBackground;
            public IntPtr lpszMenuName;
            public IntPtr lpszClassName;
            public IntPtr hIconSm;
        }

        [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW", SetLastError = true)]
        private static partial ushort RegisterClassEx(in WNDCLASSEX lpwcx);

        [LibraryImport(
            "user32.dll",
            EntryPoint = "CreateWindowExW",
            SetLastError = true,
            StringMarshalling = StringMarshalling.Utf16
        )]
        private static partial IntPtr CreateWindowEx(
            uint dwExStyle,
            string lpClassName,
            string lpWindowName,
            uint dwStyle,
            int x,
            int y,
            int nWidth,
            int nHeight,
            IntPtr hWndParent,
            IntPtr hMenu,
            IntPtr hInstance,
            IntPtr lpParam
        );

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool DestroyWindow(IntPtr hWnd);

        [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
        private static partial IntPtr LoadCursor(IntPtr hInstance, IntPtr lpCursorName);

        [LibraryImport(
            "kernel32.dll",
            EntryPoint = "GetModuleHandleW",
            StringMarshalling = StringMarshalling.Utf16
        )]
        private static partial IntPtr GetModuleHandle(string? lpModuleName);

        [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
        private static partial IntPtr DefWindowProc(
            IntPtr hWnd,
            uint msg,
            IntPtr wParam,
            IntPtr lParam
        );

        private const uint WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetForegroundWindow(IntPtr hWnd);

        /// <summary>Window procedure for the overlay: activates the main window when the overlay is clicked (instead of the overlay itself).</summary>
        [UnmanagedCallersOnly]
        private static IntPtr OverlayWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg != WM_MOUSEACTIVATE)
                return DefWindowProc(hWnd, msg, wParam, lParam);
            _ = SetForegroundWindow(GetWindow(hWnd, GW_OWNER));
            return MA_NOACTIVATE;
        }

        [LibraryImport("user32.dll")]
        private static partial int SetWindowRgn(
            IntPtr hWnd,
            IntPtr hRgn,
            [MarshalAs(UnmanagedType.Bool)] bool bRedraw
        );

        [LibraryImport("user32.dll")]
        private static partial IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        private const string OVERLAY_CLASS_NAME = "vimage_overlay";
        private const uint CS_OWNDC = 0x0020;
        private const uint WS_EX_NOACTIVATE = 0x08000000;
        private const int SW_SHOWNOACTIVATE = 4;
        private const uint GW_HWNDPREV = 3;
        private const uint GW_OWNER = 4;
        private static bool OverlayClassRegistered = false;

        /// <summary>
        /// Creates an invisible borderless window (that never takes focus and has no taskbar icon) that is always above the original window.
        /// It's made visible with <see cref="SetWindowRegion"/>.
        /// </summary>
        public static unsafe IntPtr CreateOverlayWindow(IntPtr owner)
        {
            var instance = GetModuleHandle(null);
            if (!OverlayClassRegistered)
            {
                var windowClass = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                    style = CS_OWNDC,
                    lpfnWndProc = (IntPtr)
                        (delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, IntPtr>)&OverlayWndProc,
                    hInstance = instance,
                    hCursor = LoadCursor(IntPtr.Zero, 32512), // IDC_ARROW
                    lpszClassName = Marshal.StringToHGlobalUni(OVERLAY_CLASS_NAME),
                };
                _ = RegisterClassEx(windowClass);
                OverlayClassRegistered = true;
            }

            var hWnd = CreateWindowEx(
                WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                OVERLAY_CLASS_NAME,
                "vimage",
                WS_POPUP,
                0,
                0,
                1,
                1,
                owner,
                IntPtr.Zero,
                instance,
                IntPtr.Zero
            );
            if (hWnd == IntPtr.Zero)
                return hWnd;

            SetWindowRegion(hWnd, new IntRect());
            EnableTransparency(hWnd);
            _ = ShowWindow(hWnd, SW_SHOWNOACTIVATE);
            return hWnd;
        }

        public static void DestroyOverlayWindow(IntPtr hWnd) => _ = DestroyWindow(hWnd);

        // Blur Window (behind the fullscreen overlay)
        [LibraryImport("gdi32.dll")]
        private static partial IntPtr GetStockObject(int i);

        [LibraryImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetLayeredWindowAttributes(
            IntPtr hWnd,
            uint crKey,
            byte bAlpha,
            uint dwFlags
        );

        private const string BLUR_CLASS_NAME = "vimage_blur";
        private const int BLACK_BRUSH = 4;
        private const uint LWA_ALPHA = 0x2;
        private static bool BlurClassRegistered = false;

        [UnmanagedCallersOnly]
        private static IntPtr BlurWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam) =>
            DefWindowProc(hWnd, msg, wParam, lParam);

        /// <summary>
        /// Creates a hidden, click-through window (that never takes focus and has no taskbar icon) that blurs whatever is behind it.
        /// This allows fading the blur effect in/out by adjusting the opacity of this window.
        /// </summary>
        public static unsafe IntPtr CreateBlurWindow(IntPtr owner)
        {
            var instance = GetModuleHandle(null);
            if (!BlurClassRegistered)
            {
                var windowClass = new WNDCLASSEX
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
                    lpfnWndProc = (IntPtr)
                        (delegate* unmanaged<IntPtr, uint, IntPtr, IntPtr, IntPtr>)&BlurWndProc,
                    hInstance = instance,
                    hbrBackground = GetStockObject(BLACK_BRUSH), // transparent black (shows the blur)
                    lpszClassName = Marshal.StringToHGlobalUni(BLUR_CLASS_NAME),
                };
                _ = RegisterClassEx(windowClass);
                BlurClassRegistered = true;
            }

            var hWnd = CreateWindowEx(
                WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED | WS_EX_TRANSPARENT,
                BLUR_CLASS_NAME,
                "vimage",
                WS_POPUP,
                0,
                0,
                1,
                1,
                owner,
                IntPtr.Zero,
                instance,
                IntPtr.Zero
            );
            if (hWnd == IntPtr.Zero)
                return hWnd;

            SetWindowOpacity(hWnd, 0);
            SetBlurBehind(hWnd, true);
            return hWnd;
        }

        /// <summary>Sets the opacity of a layered window (0-1).</summary>
        public static void SetWindowOpacity(IntPtr hWnd, float opacity) =>
            _ = SetLayeredWindowAttributes(
                hWnd,
                0,
                (byte)Math.Clamp(opacity * 255, 0, 255),
                LWA_ALPHA
            );

        /// <summary>Shows/hides a window without activating it.</summary>
        public static void SetWindowVisible(IntPtr hWnd, bool visible) =>
            _ = ShowWindow(hWnd, visible ? SW_SHOWNOACTIVATE : SW_HIDE);

        /// <summary>Sets the position and size of a borderless window without activating it.</summary>
        public static void SetWindowRect(IntPtr hWnd, IntRect rect) =>
            _ = SetWindowPos(
                hWnd,
                IntPtr.Zero,
                rect.Position.X,
                rect.Position.Y,
                rect.Size.X,
                rect.Size.Y,
                SWP_NOZORDER | SWP_NOACTIVATE
            );

        /// <summary>Limits the visible (and clickable) area of the window. An empty rect makes it completely invisible.</summary>
        /// <param name="rect">Area relative to the window's top-left.</param>
        public static void SetWindowRegion(IntPtr hWnd, IntRect rect) =>
            _ = SetWindowRgn(
                hWnd,
                CreateRectRgn(
                    rect.Position.X,
                    rect.Position.Y,
                    rect.Position.X + rect.Size.X,
                    rect.Position.Y + rect.Size.Y
                ),
                false
            );

        /// <summary>Moves the window in the z-order to be directly above the target window.</summary>
        public static void PlaceAbove(IntPtr hWnd, IntPtr target, bool topmost)
        {
            const uint flags = SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE;
            _ = SetWindowPos(hWnd, new IntPtr(topmost ? -1 : -2), 0, 0, 0, 0, flags);

            var above = GetWindow(target, GW_HWNDPREV);
            if (above == hWnd)
                return;
            _ = SetWindowPos(hWnd, above, 0, 0, 0, 0, flags);
        }
    }
}
