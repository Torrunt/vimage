using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using vimage.Common;
using Action = vimage.Common.Action;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for ControlBindings.xaml
    /// </summary>
    public sealed partial class ControlBindings : UserControl
    {
        public List<ControlItem> CustomActionBindings = [];
        private readonly Dictionary<Action, ControlItem> ActionBindings = [];

        public ControlBindings()
        {
            InitializeComponent();

            if (App.Config == null)
                return;
            foreach (var action in Enum.GetValues<Action>())
            {
                // (SlideshowTransitions is only a placeholder for the context menu)
                if (
                    action == Action.None
                    || action == Action.Custom
                    || action == Action.SlideshowTransitions
                )
                    continue;
                var item = new ControlItem(Helpers.ActionName(action), GetControls(action));
                ActionBindings[action] = item;
                ControlsPanel.Children.Add(item);
            }

            CustomActionBindings = [];
            foreach (var customAction in App.Config.CustomActions)
            {
                // Use the list in the config (so changes to it are saved)
                if (
                    !App.Config.CustomActionBindings.TryGetValue(
                        customAction.Name,
                        out var controls
                    )
                )
                {
                    controls = [];
                    App.Config.CustomActionBindings[customAction.Name] = controls;
                }
                AddCustomActionBinding(customAction.Name, controls);
            }
        }

        /// <summary>Gets the list of controls for an action (creating it if it doesn't exist).</summary>
        private static List<string> GetControls(Action action)
        {
            if (!App.Config!.Controls.TryGetValue(action, out var controls))
            {
                controls = [];
                App.Config.Controls[action] = controls;
            }
            return controls;
        }

        public void AddCustomActionBinding(string actionName, List<string> bindings)
        {
            var item = new ControlItem(actionName, bindings);
            _ = ControlsPanel.Children.Add(item);
            CustomActionBindings.Add(item);
        }

        public void RemoveCustomActionBinding(int index)
        {
            ControlsPanel.Children.Remove(CustomActionBindings[index]);
            CustomActionBindings.RemoveAt(index);
        }

        private void Default_Click(object sender, RoutedEventArgs e)
        {
            if (App.Config == null)
                return;

            // Reset Controls to Default
            var defaultConfig = new Config();
            App.Config.Controls = new Dictionary<Action, List<string>>(defaultConfig.Controls);

            // Point each row at its new list
            foreach (var (action, item) in ActionBindings)
            {
                item.Controls = GetControls(action);
                item.UpdateBindings();
            }
        }
    }
}
