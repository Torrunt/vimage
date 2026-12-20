using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using vimage.Window;
using Action = vimage.Common.Action;

namespace vimage.Core
{
    /// <summary>Actions on the application.</summary>
    /// <param name="getAllStateArguments">Gets the arguments that recreate the current state of the window for duplication.</param>
    internal sealed class AppOperations(
        ViewerContext context,
        WindowManager windowManager,
        Func<IEnumerable<string>> getAllStateArguments
    ) : Module(context)
    {
        private readonly WindowManager WindowManager = windowManager;
        private readonly Func<IEnumerable<string>> GetAllStateArguments = getAllStateArguments;

        public override void Setup()
        {
            AddAction(Action.Close, Close);
            AddAction(Action.ExitAll, ExitAllInstances);
            AddAction(Action.VisitWebsite, VisitWebsite);
            AddAction(Action.OpenDuplicateImage, () => OpenDuplicateWindow());
            AddAction(Action.OpenFullDuplicateImage, () => OpenDuplicateWindow(true));
        }

        private void Close()
        {
            if (WindowManager.Fullscreen)
                WindowManager.ExitFullscreen();
            else
                Context.CloseNextTick = true;
        }

        /// <param name="full">Whether to keep the current state (size, position, zoom, etc) in the new window.</param>
        public void OpenDuplicateWindow(bool full = false)
        {
            List<string> arguments = [$"\"{Context.File}\""];
            if (full)
                arguments.AddRange(GetAllStateArguments());

            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = Environment.ProcessPath,
                    Arguments = string.Join(' ', arguments),
                }
            );
        }

        public static void ExitAllInstances()
        {
            var current = Process.GetCurrentProcess();
            Process
                .GetProcessesByName(current.ProcessName)
                .Where(t => t.Id != current.Id)
                .ToList()
                .ForEach(t => t.Kill());

            current.Kill();
        }

        public static void VisitWebsite()
        {
            _ = Process.Start(
                new ProcessStartInfo
                {
                    FileName = "http://torrunt.net/vimage",
                    UseShellExecute = true,
                }
            );
        }
    }
}
