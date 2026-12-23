using System;
using System.Windows;
using System.Windows.Controls;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for General.xaml
    /// </summary>
    public sealed partial class General : UserControl
    {
        public General()
        {
            InitializeComponent();

            // Folder sort direction is only used when sorting by Folder
            if (App.Config is not null)
            {
                if (App.Config.DefaultSortBy == SortBy.Folder)
                    App.Config.DefaultSortDir = SortDirection.Folder;
                else if (App.Config.DefaultSortDir == SortDirection.Folder)
                    App.Config.DefaultSortDir = SortDirection.Ascending;
            }

            DataContext = App.Config;
            SetupLanguages();
        }

        private void SetupLanguages()
        {
            var windowsLanguage = Translations.Resolve(null);
            LanguageComboBox.Items.Add(
                new LanguageInfo("", Translations.GetDisplayName(windowsLanguage))
            );
            foreach (var language in Translations.Available())
            {
                if (
                    string.Equals(
                        language.Code,
                        windowsLanguage,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    continue;
                LanguageComboBox.Items.Add(language);
                if (
                    string.Equals(
                        language.Code,
                        App.Config?.Language,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                    LanguageComboBox.SelectedItem = language;
            }
            if (LanguageComboBox.SelectedIndex == -1)
                LanguageComboBox.SelectedIndex = 0;

            LanguageComboBox.SelectionChanged += LanguageComboBox_SelectionChanged;

            if (Translations.LoadError is { } error)
            {
                LanguageWarningText.Text =
                    $"The language file couldn't be read, so some text won't be translated. {error}";
                LanguageWarning.Visibility = Visibility.Visible;
            }
        }

        private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (
                LanguageComboBox.SelectedItem is not LanguageInfo language
                || Window.GetWindow(this) is not MainWindow window
            )
                return;

            Dispatcher.BeginInvoke(() => window.ChangeLanguage(language.Code));
        }

        private void SortByComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SortDirComboBox is null || SortDirFolderItem is null)
                return;

            var isFolder = SortByComboBox.SelectedIndex == (int)SortBy.Folder;
            if (isFolder)
                SortDirComboBox.SelectedIndex = (int)SortDirection.Folder;
            else if (SortDirComboBox.SelectedIndex == (int)SortDirection.Folder)
                SortDirComboBox.SelectedIndex = (int)SortDirection.Ascending;

            SortDirFolderItem.Visibility = isFolder ? Visibility.Visible : Visibility.Collapsed;
            SortDirComboBox.IsEnabled = !isFolder;
        }
    }
}
