using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;

namespace vimage_settings
{
    /// <summary>Limits the app to one instance and keeps its windows above always-on-top images while it's focused.</summary>
    internal static class AppWindows
    {
        /// <summary>Never read, but has to be kept so it isn't garbage collected (which would let another instance open).</summary>
        [SuppressMessage("CodeQuality", "IDE0052:Remove unread private members")]
        private static Mutex? InstanceMutex;
        private static bool Topmost = false;

        /// <summary>Focuses the instance that's already open. Returns false if there isn't one.</summary>
        public static bool FocusExistingInstance()
        {
            var path = Environment.ProcessPath ?? AppContext.BaseDirectory;
            var id = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToUpperInvariant()));
            try
            {
                InstanceMutex = new Mutex(
                    false,
                    "vimage_settings_" + Convert.ToHexString(id),
                    out var isFirst
                );
                if (isFirst)
                    return false;
            }
            catch (UnauthorizedAccessException)
            {
                // Already open with different permissions (admin)
            }

            // It might still be opening
            for (int i = 0; i < 30; i++)
            {
                var window = FindWindow(path);
                if (window != IntPtr.Zero)
                {
                    FocusWindow(window);
                    return true;
                }
                Thread.Sleep(100);
            }
            return false;
        }

        private static IntPtr FindWindow(string path)
        {
            using var current = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcessesByName(current.ProcessName))
            {
                using (process)
                {
                    if (
                        process.Id != current.Id
                        && process.MainWindowHandle != IntPtr.Zero
                        && IsAtPath(process, path)
                    )
                        return process.MainWindowHandle;
                }
            }
            return IntPtr.Zero;
        }

        private static bool IsAtPath(Process process, string path)
        {
            try
            {
                return string.Equals(
                    process.MainModule?.FileName,
                    path,
                    StringComparison.OrdinalIgnoreCase
                );
            }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException)
            {
                return e is Win32Exception; // can't be checked if it's running as admin
            }
        }

        private static void FocusWindow(IntPtr window)
        {
            if (IsIconic(window))
                ShowWindow(window, SW_RESTORE);
            SetForegroundWindow(GetLastActivePopup(window));
        }

        /// <summary>
        /// Makes the app's windows always-on-top while it's focused, if a vimage window is.
        /// Otherwise they would be stuck behind the image.
        /// </summary>
        public static void KeepAboveImages(Application app)
        {
            app.Activated += (s, e) => SetTopmost(app, IsImageTopmost());
            app.Deactivated += (s, e) => SetTopmost(app, false);
            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler((s, e) => ((Window)s).Topmost = Topmost)
            );
        }

        private static void SetTopmost(Application app, bool topmost)
        {
            if (topmost == Topmost)
                return;
            Topmost = topmost;
            foreach (Window window in app.Windows)
                window.Topmost = topmost;
            if (topmost)
                return;

            var focused = GetForegroundWindow();
            if (focused == IntPtr.Zero || IsTopmost(focused))
                return;
            foreach (Window window in app.Windows)
            {
                var handle = new WindowInteropHelper(window).Handle;
                SetWindowPos(handle, focused, 0, 0, 0, 0, MOVE_BEHIND_FLAGS);
            }
        }

        private static bool IsTopmost(IntPtr window) =>
            (GetWindowLong(window, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

        private static bool IsImageTopmost()
        {
            var processes = Process.GetProcessesByName("vimage");
            var topmost = processes.Any(p => IsTopmost(p.MainWindowHandle));
            foreach (var process in processes)
                process.Dispose();
            return topmost;
        }

        private const int SW_RESTORE = 9;
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOPMOST = 0x8;
        private const uint MOVE_BEHIND_FLAGS = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetWindowPos(
            IntPtr hWnd,
            IntPtr hWndInsertAfter,
            int x,
            int y,
            int cx,
            int cy,
            uint uFlags
        );

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetLastActivePopup(IntPtr hWnd);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr hWnd);
    }
}
