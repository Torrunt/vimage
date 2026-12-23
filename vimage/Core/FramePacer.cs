using System.Diagnostics;
using System.Runtime.InteropServices;

namespace vimage.Core
{
    /// <summary>Limits updates to the refresh rate of the window's monitor, to help reduce CPU usage.</summary>
    internal static partial class FramePacer
    {
        private const int DefaultRefreshRate = 60;
        private const int ENUM_CURRENT_SETTINGS = -1;

        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DEVMODEW
        {
            [FieldOffset(68)]
            public ushort dmSize;

            [FieldOffset(184)]
            public uint dmDisplayFrequency;
        }

        [LibraryImport(
            "user32.dll",
            EntryPoint = "EnumDisplaySettingsW",
            StringMarshalling = StringMarshalling.Utf16
        )]
        private static partial int EnumDisplaySettings(
            string lpszDeviceName,
            int iModeNum,
            ref DEVMODEW lpDevMode
        );

        private static long FrameStart;
        private static long FrameTicks = Stopwatch.Frequency / DefaultRefreshRate;
        private static long RefreshRateCheckedAt;
        private static bool RefreshRateChecked = false;

        /// <summary>Wait for the next frame based on the monitor's refresh rate.</summary>
        public static void WaitForNextFrame(nint window)
        {
            long now = Stopwatch.GetTimestamp();

            // (checked again every second in-case the window moved to a different monitor)
            if (!RefreshRateChecked || now - RefreshRateCheckedAt > Stopwatch.Frequency)
            {
                FrameTicks = Stopwatch.Frequency / GetRefreshRate(window);
                RefreshRateCheckedAt = now;
                RefreshRateChecked = true;
            }

            long next = FrameStart + FrameTicks;
            if (now < next)
            {
                MessageWait.Sleep(Stopwatch.GetElapsedTime(now, next).TotalMilliseconds);
                FrameStart = next;
            }
            else
            {
                // Late? continue if not by much, otherwise start a new schedule
                FrameStart = now - next < FrameTicks ? next : now;
            }
        }

        private static int GetRefreshRate(nint window)
        {
            var device = System.Windows.Forms.Screen.FromHandle(window).DeviceName;
            var mode = new DEVMODEW { dmSize = 220 };
            if (
                EnumDisplaySettings(device, ENUM_CURRENT_SETTINGS, ref mode) == 0
                || mode.dmDisplayFrequency <= 1 // 0 or 1 = hardware default
            )
                return DefaultRefreshRate;

            // +1 to account for Windows rounding down (eg: 59.95 Hz is returned as 59)
            return (int)mode.dmDisplayFrequency + 1;
        }
    }
}
