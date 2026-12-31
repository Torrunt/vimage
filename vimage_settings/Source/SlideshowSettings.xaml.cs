using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    public sealed partial class SlideshowSettings : UserControl
    {
        public SlideshowSettings()
        {
            InitializeComponent();

            // Reload transitions when opening this page (in-case they were edited)
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible)
                    LoadTransitions();
            };
        }

        private void LoadTransitions()
        {
            if (App.Config is null)
                return;
            List<TransitionOption> options =
            [
                .. Transitions.Get(App.Config).Select(t => new TransitionOption(t.Id, t.Name)),
            ];
            TransitionList.ItemsSource = new List<object>([new AllOption(options), .. options]);
            TransitionCard.Visibility =
                options.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private sealed class AllOption : INotifyPropertyChanged
        {
            private readonly List<TransitionOption> Options;

            public AllOption(List<TransitionOption> options)
            {
                Options = options;
                foreach (var option in options)
                    option.PropertyChanged += (s, e) =>
                        PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
            }

            public event PropertyChangedEventHandler? PropertyChanged;

            public string Name { get; } = Translations.Get("Slideshow.Transition.SelectAll");

            public override string ToString() => Name;

            public bool? IsSelected
            {
                get
                {
                    int count = Options.Count(o => o.IsSelected);
                    return count == 0 ? false
                        : count == Options.Count ? true
                        : null;
                }
                set
                {
                    bool select = IsSelected != true;
                    foreach (var option in Options)
                        option.IsSelected = select;
                }
            }
        }

        private sealed class TransitionOption(string id, string name) : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;

            public string Name { get; } = name;

            // (for screen readers)
            public override string ToString() => Name;

            public bool IsSelected
            {
                get => App.Config?.SlideshowTransitions.Contains(id) == true;
                set
                {
                    var selected = App.Config?.SlideshowTransitions;
                    if (selected is null)
                        return;
                    if (!value)
                        selected.RemoveAll(n => n == id);
                    else if (!selected.Contains(id))
                        selected.Add(id);
                    PropertyChanged?.Invoke(this, new(nameof(IsSelected)));
                }
            }
        }

        private void EditTransitions_Click(object sender, RoutedEventArgs e)
        {
            if (App.Config is null)
                return;
            var editor = new TransitionEditor(App.Config) { Owner = Window.GetWindow(this) };
            if (editor.ShowDialog() == true)
                LoadTransitions();
        }
    }
}
