using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace vimage.Core
{
    /// <summary>
    /// Blocks the UI thread until it has window messages to process (or is woken from another thread),
    /// so the main loop doesn't have to poll when there's nothing to do.
    /// </summary>
    internal static partial class MessageWait
    {
        private const uint QS_ALLINPUT = 0x04FF;
        private const uint MWMO_INPUTAVAILABLE = 0x0004;
        private const uint INFINITE = 0xFFFFFFFF;
        private const uint CREATE_WAITABLE_TIMER_HIGH_RESOLUTION = 0x00000002;
        private const uint TIMER_ALL_ACCESS = 0x001F0003;

        [LibraryImport("user32.dll", SetLastError = true)]
        private static partial uint MsgWaitForMultipleObjectsEx(
            uint nCount,
            [In] nint[] pHandles,
            uint dwMilliseconds,
            uint dwWakeMask,
            uint dwFlags
        );

        [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
        private static partial nint CreateWaitableTimerEx(
            nint lpTimerAttributes,
            nint lpTimerName,
            uint dwFlags,
            uint dwDesiredAccess
        );

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial int SetWaitableTimer(
            nint hTimer,
            in long lpDueTime,
            int lPeriod,
            nint pfnCompletionRoutine,
            nint lpArgToCompletionRoutine,
            int fResume
        );

        [LibraryImport("kernel32.dll", SetLastError = true)]
        private static partial uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

        private static readonly AutoResetEvent WakeEvent = new(false);

        /// <summary>High resolution timer for timeouts (0 if not supported).</summary>
        private static readonly nint Timer = CreateWaitableTimerEx(
            0,
            0,
            CREATE_WAITABLE_TIMER_HIGH_RESOLUTION,
            TIMER_ALL_ACCESS
        );

        private static readonly nint[] Handles =
            Timer != 0
                ? [WakeEvent.SafeWaitHandle.DangerousGetHandle(), Timer]
                : [WakeEvent.SafeWaitHandle.DangerousGetHandle()];

        /// <summary>
        /// Waits until this thread's message queue has input, <see cref="Wake"/> is called, or the timeout passes.
        /// </summary>
        public static void Wait(double timeoutMilliseconds)
        {
            if (StartTimer(timeoutMilliseconds))
            {
                _ = MsgWaitForMultipleObjectsEx(
                    (uint)Handles.Length,
                    Handles,
                    INFINITE,
                    QS_ALLINPUT,
                    MWMO_INPUTAVAILABLE
                );
                return;
            }

            _ = MsgWaitForMultipleObjectsEx(
                (uint)Handles.Length,
                Handles,
                (uint)Math.Ceiling(timeoutMilliseconds),
                QS_ALLINPUT,
                MWMO_INPUTAVAILABLE
            );
        }

        /// <summary>Sleeps for the given time (not woken by input).</summary>
        public static void Sleep(double milliseconds)
        {
            if (milliseconds <= 0)
                return;
            if (StartTimer(milliseconds))
                _ = WaitForSingleObject(Timer, INFINITE);
            else
                Thread.Sleep((int)Math.Ceiling(milliseconds));
        }

        private static bool StartTimer(double milliseconds)
        {
            if (Timer == 0)
                return false;
            long dueTime = -Math.Max(1, (long)Math.Ceiling(milliseconds * 10_000));
            return SetWaitableTimer(Timer, dueTime, 0, 0, 0, 0) != 0;
        }

        /// <summary>Wakes a thread blocked with <see cref="Wait"/>. Safe to call from any thread.</summary>
        public static void Wake() => WakeEvent.Set();
    }
}
