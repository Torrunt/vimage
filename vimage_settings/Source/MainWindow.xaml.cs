using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Navigation;
using vimage.Common;

namespace vimage_settings
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public sealed partial class MainWindow : Window
    {
        private readonly Dictionary<RadioButton, FrameworkElement> Pages;

        public MainWindow()
        {
            InitializeComponent();
            DataContext = App.Config;

            Pages = new()
            {
                [NavGeneral] = GeneralPage,
                [NavDisplay] = DisplayPage,
                [NavZoom] = ZoomPage,
                [NavAnimation] = AnimationPage,
                [NavFullscreen] = FullscreenPage,
                [NavSlideshow] = SlideshowPage,
                [NavControls] = ControlBindings,
                [NavContextMenu] = ContextMenuEditor,
                [NavCustomActions] = CustomActions,
                [NavFileAssociations] = FileAssociations,
                [NavAbout] = AboutPage,
            };
            NavGeneral.IsChecked = true;

            UpdateLink.NavigateUri = new Uri(UpdateChecker.ReleasePage);
            UpdateChecker.Changed += ShowUpdateNotice;
            ShowUpdateNotice();
        }

        protected override void OnClosed(EventArgs e)
        {
            UpdateChecker.Changed -= ShowUpdateNotice;
            base.OnClosed(e);
        }

        private void ShowUpdateNotice()
        {
            if (UpdateChecker.State == UpdateState.Checking)
                return;

            var available = UpdateChecker.State == UpdateState.Available;
            UpdateNotice.Visibility = available ? Visibility.Visible : Visibility.Collapsed;
        }

        private void Nav_Checked(object sender, RoutedEventArgs e)
        {
            if (Pages is null || sender is not RadioButton nav)
                return;

            foreach (var (button, page) in Pages)
                page.Visibility = button == nav ? Visibility.Visible : Visibility.Collapsed;
            PageTitle.Text = nav.Content as string;
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            _ = Process.Start(
                new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true }
            );
            e.Handled = true;
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            _ = ((UIElement)sender).Focus(); // unfocus any textboxes so their changes are saved
            ContextMenuEditor.Save();

            try
            {
                App.Config?.Save(
                    System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json")
                );
                ShowSaved();
            }
            catch (UnauthorizedAccessException)
            {
                App.ShowNoWritePermissionError();
            }
        }

        public void ChangeLanguage(string code)
        {
            if (App.Config is null || code == App.Config.Language)
                return;

            // Update labels in the context menu (if the user hasn't manually changed them)
            ContextMenuEditor.Save();
            var from = Translations.LoadTable(App.Config.Language);
            var to = Translations.LoadTable(code);
            Config.RelabelContextMenu(App.Config.ContextMenu, from, to);
            Config.RelabelContextMenu(App.Config.ContextMenu_Animation, from, to);

            App.Config.Language = code;
            Translations.SetLanguage(code);
            App.UpdateSharedText();

            var window = new MainWindow
            {
                WindowStartupLocation = WindowStartupLocation.Manual,
                Left = Left,
                Top = Top,
            };
            var page = Pages.Keys.FirstOrDefault(nav => nav.IsChecked == true)?.Name;
            if (page is not null && window.FindName(page) is RadioButton nav)
                nav.IsChecked = true;
            if (WindowState == WindowState.Maximized)
                window.WindowState = WindowState.Maximized;

            // Refresh the window
            Application.Current.MainWindow = window;
            window.Show();
            foreach (var other in Application.Current.Windows.OfType<Window>().ToList())
            {
                if (other != window)
                    other.Close();
            }
        }

        private void ShowSaved()
        {
            var fade = new DoubleAnimationUsingKeyFrames();
            fade.KeyFrames.Add(
                new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(0.15)))
            );
            fade.KeyFrames.Add(
                new LinearDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.15)))
            );
            fade.KeyFrames.Add(
                new LinearDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(2.6)))
            );
            SavedText.BeginAnimation(OpacityProperty, fade);
        }
    }
}
