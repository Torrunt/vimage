using System;
using System.Collections.Generic;

namespace vimage.Modules
{
    /// <summary>
    /// Applies command-line style arguments (from launch arguments or custom actions starting with '-').
    /// Each module registers its own arguments.
    /// </summary>
    internal sealed class CommandLineArgs
    {
        /// <summary>Takes the next argument (if there is one) and returns true if it was used as the value.</summary>
        private readonly Dictionary<string, Func<string?, bool>> Handlers = [];

        /// <summary>If true; toggles will all be set to the same value as the first one.</summary>
        private bool ToggleSync = false;

        /// <summary>Value toggles are synced to (-1 if there isn't one yet).</summary>
        private int ToggleSyncValue = -1;

        /// <summary>Called after all the arguments have been applied.</summary>
        public event Action? Applied;

        public CommandLineArgs()
        {
            Register("-toggleSync", () => ToggleSync = true);
        }

        public void Register(string name, Action run) =>
            Handlers.Add(
                name,
                _ =>
                {
                    run();
                    return false;
                }
            );

        public void Register<T>(string name, Action<T> apply)
            where T : IParsable<T> =>
            Handlers.Add(
                name,
                next =>
                {
                    if (!T.TryParse(next, null, out var value))
                        return false;
                    apply(value);
                    return true;
                }
            );

        public void RegisterToggle(string name, Func<int, bool> toggle) =>
            Handlers.Add(
                name,
                next =>
                {
                    if (int.TryParse(next, out var value) && value is 0 or 1)
                    {
                        _ = toggle(value);
                        return true;
                    }

                    var result = toggle(ToggleSyncValue);
                    if (ToggleSync && ToggleSyncValue == -1)
                        ToggleSyncValue = result ? 1 : 0;
                    return false;
                }
            );

        public void ApplyArguments(string[] args, bool ignoreFirst = false)
        {
            ToggleSync = false;
            ToggleSyncValue = -1;

            for (int i = ignoreFirst ? 1 : 0; i < args.Length; i++)
            {
                if (!Handlers.TryGetValue(args[i], out var handler))
                    continue;
                var usedNext = handler(i + 1 < args.Length ? args[i + 1] : null);
                if (usedNext)
                    i++;
            }

            Applied?.Invoke();
        }
    }
}
