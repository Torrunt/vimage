using System;
using System.Runtime.InteropServices;

namespace vimage.UI
{
    /// <summary>Helpers for matching the look of Windows.</summary>
    internal static partial class WindowsTheme
    {
        [LibraryImport("dwmapi.dll")]
        private static partial int DwmSetWindowAttribute(
            IntPtr hwnd,
            int attr,
            ref int value,
            int size
        );

        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWA_BORDER_COLOR = 34;
        private const int DWMWCP_ROUNDSMALL = 3;

        /// <summary>Whether apps are set to use dark mode in the Windows settings.</summary>
        public static bool IsSystemDarkMode()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"
                );
                return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Rounds the popup's corners and sets its border colour (Windows 11 only, ignored elsewhere).</summary>
        public static void ApplyWindowStyle(IntPtr hwnd, bool dark)
        {
            int corner = DWMWCP_ROUNDSMALL;
            _ = DwmSetWindowAttribute(
                hwnd,
                DWMWA_WINDOW_CORNER_PREFERENCE,
                ref corner,
                sizeof(int)
            );
            int border = dark ? 0x00404040 : 0x00E5E5E5; // 0x00BBGGRR
            _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, ref border, sizeof(int));
        }
    }
}
