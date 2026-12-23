using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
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
            var version = Assembly
                .GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion.Split('+')[0]
                ?? "#";
            VersionLabel.Text = Translations.Format("About.Version", version);

            // Get largest version of the icon
            var decoder = BitmapDecoder.Create(
                new Uri("pack://application:,,,/Resources/icon.ico"),
                BitmapCreateOptions.None,
                BitmapCacheOption.OnLoad
            );
            AppIcon.Source = decoder.Frames.MaxBy(f => f.PixelWidth);
        }

        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            _ = Process.Start(
                new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true }
            );
            e.Handled = true;
        }
    }
}
