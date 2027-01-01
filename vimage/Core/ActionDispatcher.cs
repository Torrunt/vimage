using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage.Core
{
    /// <param name="Run">What the action does.</param>
    /// <param name="WhileHeld">Happens while the key/button is down instead of on release.</param>
    /// <param name="WhenLocked">Can still be used while the window is locked.</param>
    /// <param name="IsChecked">Whether the action's context menu item should be ticked.</param>
    /// <param name="NeedsFile">Hides the action's context menu item when there is no file (ie: viewing a clipboard image).</param>
    internal sealed record ActionHandler(
        System.Action Run,
        bool WhileHeld = false,
        bool WhenLocked = false,
        Func<bool>? IsChecked = null,
        bool NeedsFile = false
    );

    /// <param name="Start">Called when the key/button is pressed (repeatedly while a key is held).</param>
    /// <param name="End">Called when the key/button is released.</param>
    /// <param name="Cancel">Called if the window loses focus.</param>
    /// <param name="BlocksRelease">If set; checked on release to see if other actions on the same key/button should be prevented (others are always prevented while it's held).</param>
    internal sealed record ModifierHandler(
        System.Action Start,
        System.Action End,
        System.Action Cancel,
        Func<bool>? BlocksRelease = null
    );

    /// <summary>An item of a list that replaces an action's item in the context menu (ie: the slideshow transitions).</summary>
    /// <param name="Label">Text of the context menu item.</param>
    /// <param name="Run">What the action does.</param>
    /// <param name="IsChecked">Whether the item should be ticked.</param>
    /// <param name="KeepOpen">Keeps the menu open when it's clicked (ie: so multiple can ticked).</param>
    internal sealed record MenuListEntry(
        string Label,
        System.Action Run,
        Func<bool> IsChecked,
        bool KeepOpen = false
    );

    /// <param name="Entries">Gets the items (called when the context menu is loaded).</param>
    /// <param name="NeedsFile">Hides the items when there is no file (ie: viewing a clipboard image).</param>
    internal sealed record MenuList(
        Func<IEnumerable<MenuListEntry>> Entries,
        bool NeedsFile = false
    );

    /// <summary>
    /// Runs actions (from controls, the context menu and custom actions).
    /// What each action does is registered by the modules.
    /// </summary>
    internal sealed class ActionDispatcher(ViewerContext context)
    {
        private readonly Dictionary<Action, ActionHandler> Handlers = [];
        private readonly Dictionary<Action, ModifierHandler> ModifierHandlers = [];
        private readonly Dictionary<Action, MenuList> ListHandlers = [];
        private readonly List<Func<Action, bool>> Interceptors = [];

        private Config Config => context.Config;

        public IReadOnlyDictionary<Action, ActionHandler> Registered => Handlers;

        /// <summary>Actions that are active while held down (multiple can be active simultaneously).</summary>
        public IReadOnlyDictionary<Action, ModifierHandler> Modifiers => ModifierHandlers;

        /// <summary>Actions that are replaced by a list of items in the context menu.</summary>
        public IReadOnlyDictionary<Action, MenuList> Lists => ListHandlers;

        /// <summary>Called just before an action or modifier starts (with null for custom actions).</summary>
        public event Action<Action?>? Starting;

        public void Register(Action action, ActionHandler handler) => Handlers.Add(action, handler);

        /// <summary>Registers a list of items to show in the context menu using.</summary>
        public void RegisterList(
            Action action,
            Func<IEnumerable<MenuListEntry>> entries,
            bool needsFile = false
        ) => ListHandlers.Add(action, new MenuList(entries, needsFile));

        /// <summary>Adds an action interceptor to allow modules to override actions. Returns true if it was handled.</summary>
        public void AddInterceptor(Func<Action, bool> intercept) => Interceptors.Add(intercept);

        public void RegisterModifier(Action action, ModifierHandler handler) =>
            ModifierHandlers.Add(
                action,
                handler with
                {
                    Start = () =>
                    {
                        Starting?.Invoke(action);
                        handler.Start();
                    },
                }
            );

        public void DoAction(Action action)
        {
            if (!Handlers.TryGetValue(action, out var handler))
                return;
            foreach (var intercept in Interceptors)
            {
                if (intercept(action))
                    return;
            }
            Starting?.Invoke(action);
            handler.Run();
        }

        public void DoCustomAction(string actionKey)
        {
            var a = Config.CustomActions.FirstOrDefault((a) => a.Name == actionKey);
            var action = a?.Func;
            if (action == null || action == "")
                return;

            Starting?.Invoke(null);

            if (action.StartsWith('-'))
            {
                // Apply arguments to current instance of vimage
                context.Arguments.ApplyArguments(action.Split(' '));
                return;
            }

            var file = context.File;

            // Open new process with arguments
            if (file == "" && (action.Contains("%f") || action.Contains("%d")))
                return; // don't do the action if it requires the Filename but there isn't one

            action = action.Replace("%f", "\"" + file + "\"");
            action = action.Replace("%d", Path.GetDirectoryName(file) + "\\");

            // Split exe and arguments by the first space (regex to exclude the spaces within the quotes of the exe's path)
            var s = Actions.CustomActionSplitRegex().Split(action, 2);

            if (s[0].Contains('%'))
                s[0] = Environment.ExpandEnvironmentVariables(s[0]);

            try
            {
                _ = Process.Start(
                    new ProcessStartInfo
                    {
                        FileName = s[0],
                        Arguments = s[1],
                        UseShellExecute = true,
                    }
                );
            }
            catch (Exception) { }
        }
    }
}
