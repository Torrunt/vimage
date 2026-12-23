// vimage - http://torrunt.net/vimage
// Corey Zeke Womack (Torrunt) - me@torrunt.net

using System;
using vimage.Common;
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

            // Validate the file and setup Sentry in the background
            var fileCheck = System.Threading.Tasks.Task.Run(() => CheckFile(file));

            new ImageViewer(file, args, fileCheck).Run();
        }

        private static FileCheck CheckFile(string file)
        {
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
                    return new FileCheck(null, FileError.UnknownFormat);
                }
                catch (ImageMagick.MagickCorruptImageErrorException)
                {
                    return new FileCheck(null, FileError.Corrupted);
                }
                if (!MagickUtils.IsSupportedFileType(imageInfo.Format))
                    return new FileCheck(null, FileError.UnknownFormat);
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
            return new FileCheck(imageInfo, null);
        }
    }

    /// <summary>The results from a file check - either the image info or an error.</summary>
    internal readonly record struct FileCheck(ImageMagick.MagickImageInfo? Info, FileError? Error);

    /// <summary>An error message, as language keys (looked up when shown, once the config's language is set).</summary>
    internal sealed record FileError(string MessageKey, string TitleKey)
    {
        public static readonly FileError UnknownFormat = new(
            "Error.UnknownFormat",
            "Error.UnknownFormat.Title"
        );
        public static readonly FileError Corrupted = new(
            "Error.Corrupted",
            "Error.Corrupted.Title"
        );

        public void Show() =>
            System.Windows.Forms.MessageBox.Show(
                Translations.Get(MessageKey),
                Translations.Get(TitleKey)
            );
    }
}
