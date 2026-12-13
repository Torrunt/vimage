using System.Runtime.InteropServices;
using System.Threading;

namespace vimage.Utils
{
    /// <summary>
    /// Blocks the UI thread until it has window messages to process (or is woken from another thread),
    /// so the main loop doesn't have to poll when there's nothing to do.
    /// </summary>
    internal static partial class MessageWait
    {
        private const uint QS_ALLINPUT = 0x04FF;
        private const uint MWMO_INPUTAVAILABLE = 0x0004;

        [LibraryImport("user32.dll", SetLastError = true)]
        private static partial uint MsgWaitForMultipleObjectsEx(
            uint nCount,
            [In] nint[] pHandles,
            uint dwMilliseconds,
            uint dwWakeMask,
            uint dwFlags
        );

        private static readonly AutoResetEvent WakeEvent = new(false);
        private static readonly nint[] Handles = [WakeEvent.SafeWaitHandle.DangerousGetHandle()];

        /// <summary>
        /// Waits until this thread's message queue has input, <see cref="Wake"/> is called, or the timeout passes.
        /// </summary>
        public static void Wait(uint timeoutMilliseconds) =>
            _ = MsgWaitForMultipleObjectsEx(
                (uint)Handles.Length,
                Handles,
                timeoutMilliseconds,
                QS_ALLINPUT,
                MWMO_INPUTAVAILABLE
            );

        /// <summary>Wakes a thread blocked with <see cref="Wait"/>. Safe to call from any thread.</summary>
        public static void Wake() => WakeEvent.Set();
    }
}
