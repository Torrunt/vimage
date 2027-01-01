using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for About.xaml
    /// </summary>
    public sealed partial class About : UserControl
    {
        public About()
        {
            InitializeComponent();
            DataContext = App.Config;
            VersionLabel.Text = Translations.Format("About.Version", UpdateChecker.CurrentVersion);

            UpdateLink.NavigateUri = new Uri(UpdateChecker.ReleasePage);
            Loaded += (_, _) =>
            {
                UpdateChecker.Changed -= ShowUpdateState;
                UpdateChecker.Changed += ShowUpdateState;
                ShowUpdateState();
            };
            Unloaded += (_, _) => UpdateChecker.Changed -= ShowUpdateState;

            // Get largest version of the icon
            var decoder = BitmapDecoder.Create(
                new Uri("pack://application:,,,/Resources/icon.ico"),
                BitmapCreateOptions.None,
                BitmapCacheOption.OnLoad
            );
            AppIcon.Source = decoder.Frames.MaxBy(f => f.PixelWidth);
        }

        private void ShowUpdateState()
        {
            var state = UpdateChecker.State;
            var checking = state == UpdateState.Checking;
            CheckSpinner.Visibility = checking ? Visibility.Visible : Visibility.Collapsed;

            if (checking && UpdateCard.Header is not null)
                return;

            UpdateCard.Header = state switch
            {
                UpdateState.UpToDate => Translations.Get("Update.UpToDate"),
                UpdateState.Available => Translations.Format(
                    "Update.Available",
                    UpdateChecker.LatestVersion
                ),
                UpdateState.Failed => Translations.Get("Update.Failed"),
                _ => Translations.Get("Update.NotChecked"),
            };
            UpdateNotice.Visibility =
                state == UpdateState.Available ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void CheckNow_Click(object sender, RoutedEventArgs e) =>
            await UpdateChecker.CheckAsync();

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            _ = Process.Start(
                new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true }
            );
            e.Handled = true;
        }
    }
}
