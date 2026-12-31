using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    public sealed partial class AnimationSettings : UserControl
    {
        /// <summary>A setting for which transition to use with duration override.</summary>
        /// <param name="GetDuration">The transition's default duration.</param>
        private sealed record TransitionSetting(
            ComboBox ComboBox,
            NumberBox DurationBox,
            Func<Config, string> Get,
            Action<Config, string> Set,
            Func<Transition, float> GetDuration
        );

        private readonly TransitionSetting[] Settings;
        private bool LoadingTransitions = false;

        public AnimationSettings()
        {
            InitializeComponent();

            Settings =
            [
                new(
                    OpenTransitionComboBox,
                    OpenDurationBox,
                    c => c.OpenTransition,
                    (c, id) => c.OpenTransition = id,
                    t => t.Incoming?.Duration ?? 0
                ),
                new(
                    CloseTransitionComboBox,
                    CloseDurationBox,
                    c => c.CloseTransition,
                    (c, id) => c.CloseTransition = id,
                    t => t.Outgoing?.Duration ?? 0
                ),
                new(
                    NextTransitionComboBox,
                    NextDurationBox,
                    c => c.NextImageTransition,
                    (c, id) => c.NextImageTransition = id,
                    t => t.Duration
                ),
                new(
                    PrevTransitionComboBox,
                    PrevDurationBox,
                    c => c.PrevImageTransition,
                    (c, id) => c.PrevImageTransition = id,
                    t => t.Duration
                ),
            ];
            foreach (var setting in Settings)
            {
                setting.ComboBox.SelectionChanged += (s, e) =>
                {
                    if (LoadingTransitions || App.Config is not { } config)
                        return;
                    setting.Set(config, SelectedTransition(setting)?.Id ?? "");
                    UpdateDuration(setting);
                };
            }

            // Reload transitions when opening this page (in-case they were edited)
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                    LoadTransitions();
            };
        }

        private static Transition? SelectedTransition(TransitionSetting setting) =>
            (setting.ComboBox.SelectedItem as TransitionChoice)?.Transition;

        private void LoadTransitions()
        {
            if (App.Config is not { } config)
                return;
            List<TransitionChoice> choices =
            [
                new(null, Translations.Get("Animation.ImageTransition.None")),
                .. Transitions
                    .Get(config)
                    .Select(t => new TransitionChoice(t.ToTransition(), t.Name)),
            ];

            LoadingTransitions = true;
            foreach (var setting in Settings)
            {
                var id = setting.Get(config);
                setting.ComboBox.ItemsSource = choices;
                setting.ComboBox.SelectedItem = choices.Find(c => c.Transition?.Id == id)
                    ?? choices[0];
                UpdateDuration(setting);
            }
            LoadingTransitions = false;
        }

        private static void UpdateDuration(TransitionSetting setting)
        {
            var transition = SelectedTransition(setting);
            setting.DurationBox.IsEnabled = transition is not null;
            setting.DurationBox.DefaultValue = transition is null
                ? null
                : (int)setting.GetDuration(transition);
        }

        private void EditTransitions_Click(object sender, RoutedEventArgs e)
        {
            if (App.Config is not { } config)
                return;
            var selected = Settings.Select(s => s.Get(config)).FirstOrDefault(id => id != "");
            var editor = new TransitionEditor(config, selected) { Owner = Window.GetWindow(this) };
            if (editor.ShowDialog() == true)
                LoadTransitions();
        }

        private sealed record TransitionChoice(Transition? Transition, string Name)
        {
            public override string ToString() => Name;
        }
    }
}
