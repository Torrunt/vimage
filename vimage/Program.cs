// vimage - http://torrunt.net/vimage
// Corey Zeke Womack (Torrunt) - me@torrunt.net

using System;
using vimage.Loading;

namespace vimage
{
    internal sealed class Program
    {
        public const string SENTRY_DSN = "";

        private static void Main(string[] args)
        {
            // List file types command line argument?
            // Used by the settings app to get a json file of all the file types supported by ImageMagick
            if (args.Length == 2 && args[0] == Common.FileTypes.ListArgument)
            {
                Common.FileTypes.Save(args[1], MagickUtils.GetSupportedFileTypes());
                return;
            }

            string file = "";
            if (args.Length > 0)
            {
                file = args[0];
                if (!System.IO.File.Exists(file))
                    return;
                // Normalise file path (relative or has forward slashes)
                file = System.IO.Path.GetFullPath(file);
            }

            // Load the config in the background
            Core.ConfigManager.StartLoading();

            // Extension supported?
            ImageMagick.MagickImageInfo? imageInfo = null;
            if (file != "")
            {
                try
                {
                    imageInfo = new ImageMagick.MagickImageInfo(
                        file,
                        MagickUtils.GetDefaultMagickReadSettings()
                    );
                }
                catch (ImageMagick.MagickMissingDelegateErrorException)
                {
                    System.Windows.Forms.MessageBox.Show(
                        "vimage does not support this file format.",
                        "vimage - Unknown File Format"
                    );
                    return;
                }
                catch (ImageMagick.MagickCorruptImageErrorException)
                {
                    System.Windows.Forms.MessageBox.Show(
                        "The file appears to be corrupted and cannot be opened.",
                        "vimage - Corrupted File"
                    );
                    return;
                }
                if (!MagickUtils.IsSupportedFileType(imageInfo.Format))
                {
                    System.Windows.Forms.MessageBox.Show(
                        "vimage does not support this file format.",
                        "vimage - Unknown File Format"
                    );
                    return;
                }
            }

            // Setup Sentry
            Sentry.SentrySdk.Init(options =>
            {
                options.Dsn = SENTRY_DSN;
                options.IsGlobalModeEnabled = true;
                options.AutoSessionTracking = true;
            });
            if (imageInfo != null)
            {
                Sentry.SentrySdk.ConfigureScope(scope =>
                {
                    scope.Contexts["File"] = new
                    {
                        Path = file,
                        Format = Enum.GetName(imageInfo.Format),
                        imageInfo.Width,
                        imageInfo.Height,
                        imageInfo.Orientation,
                    };
                });
            }

            new ImageViewer(file, args).Run();
        }
    }
}
