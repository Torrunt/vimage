using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Navigation;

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
                [NavControls] = ControlBindings,
                [NavContextMenu] = ContextMenuEditor,
                [NavCustomActions] = CustomActions,
                [NavFileAssociations] = FileAssociations,
                [NavAbout] = AboutPage,
            };
            NavGeneral.IsChecked = true;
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
                MessageBox.Show(
                    "vimage does not have write permissions for the folder it's located in.\nPlease place it somewhere else (or set it to run as admin).",
                    "vimage - Error"
                );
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
