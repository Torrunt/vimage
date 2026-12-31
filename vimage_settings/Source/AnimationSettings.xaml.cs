using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    public sealed partial class AnimationSettings : UserControl
    {
        private bool LoadingTransitions = false;

        public AnimationSettings()
        {
            InitializeComponent();

            NextTransitionComboBox.SelectionChanged += (s, e) =>
            {
                if (!LoadingTransitions && App.Config is { } config)
                    config.NextImageTransition = SelectedId(NextTransitionComboBox);
            };
            PrevTransitionComboBox.SelectionChanged += (s, e) =>
            {
                if (!LoadingTransitions && App.Config is { } config)
                    config.PrevImageTransition = SelectedId(PrevTransitionComboBox);
            };

            // Reload transitions when opening this page (in-case they were edited)
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                    LoadTransitions();
            };
        }

        private static string SelectedId(ComboBox comboBox) =>
            (comboBox.SelectedItem as TransitionChoice)?.Id ?? "";

        private void LoadTransitions()
        {
            if (App.Config is not { } config)
                return;
            List<TransitionChoice> choices =
            [
                new("", Translations.Get("Animation.ImageTransition.None")),
                .. Transitions.Get(config).Select(t => new TransitionChoice(t.Id, t.Name)),
            ];

            LoadingTransitions = true;
            Fill(NextTransitionComboBox, choices, config.NextImageTransition);
            Fill(PrevTransitionComboBox, choices, config.PrevImageTransition);
            LoadingTransitions = false;
        }

        private static void Fill(ComboBox comboBox, List<TransitionChoice> choices, string id)
        {
            comboBox.ItemsSource = choices;
            comboBox.SelectedItem = choices.Find(c => c.Id == id) ?? choices[0];
        }

        private void EditTransitions_Click(object sender, RoutedEventArgs e)
        {
            if (App.Config is not { } config)
                return;
            var selected =
                config.NextImageTransition != ""
                    ? config.NextImageTransition
                    : config.PrevImageTransition;
            var editor = new TransitionEditor(config, selected) { Owner = Window.GetWindow(this) };
            if (editor.ShowDialog() == true)
                LoadTransitions();
        }

        private sealed record TransitionChoice(string Id, string Name)
        {
            public override string ToString() => Name;
        }
    }
}
