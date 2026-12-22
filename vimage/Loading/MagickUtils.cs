using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ImageMagick;
using ImageMagick.Formats;
using vimage.Common;

namespace vimage.Loading
{
    /// <summary>Helpers for reading image files and their details.</summary>
    internal static class MagickUtils
    {
        public static MagickImage? GetMagickImage(
            string fileName,
            MagickReadSettings? settings = null,
            MagickImageInfo? info = null
        )
        {
            info ??= GetMagickImageInfo(fileName);
            if (info is not null && info.Format == MagickFormat.Ico)
                return GetMagickImageIco(fileName);

            var image = settings is null
                ? new MagickImage(
                    fileName,
                    GetDefaultMagickReadSettings(s => s.BackgroundColor = MagickColors.None)
                )
                : new MagickImage(fileName, settings);
            if (image is null)
                return null;
            image.Format = MagickFormat.Rgba;
            return image;
        }

        /// <summary>Gets the highest resolution image in the .ico</summary>
        private static MagickImage? GetMagickImageIco(string fileName)
        {
            using var images = new MagickImageCollection(fileName);
            var best = images.OrderByDescending(i => i.Width * i.Height).First();
            return new MagickImage(best);
        }

        public static MagickImageInfo? GetMagickImageInfo(string fileName)
        {
            MagickImageInfo? info = null;
            try
            {
                info = new MagickImageInfo(fileName, GetDefaultMagickReadSettings());
            }
            catch
            {
                // Ignore errors
            }
            return info;
        }

        public static MagickReadSettings GetDefaultMagickReadSettings(
            Action<MagickReadSettings>? configure = null
        )
        {
            var settings = new MagickReadSettings(
                // Fixed loading issues with bmp files invalid file size info
                new BmpReadDefines { IgnoreFileSize = true }
            );
            configure?.Invoke(settings);
            return settings;
        }

        /// <summary>Returns Orientation from the EXIF data of a jpg.</summary>
        public static int GetDefaultRotationFromEXIF(string path)
        {
            using var image = new MagickImage();
            image.Ping(path, GetDefaultMagickReadSettings());
            return GetDefaultRotation(image);
        }

        /// <summary>Returns rotation from the EXIF Orientation of an already read/pinged image.</summary>
        public static int GetDefaultRotation(IMagickImage image)
        {
            var exif = image.GetExifProfile();
            if (exif is null)
                return 0;

            var orientation = exif.GetValue(ExifTag.Orientation)?.Value ?? 1;
            return orientation switch
            {
                3 or 4 => 180,
                5 or 6 => 90,
                7 or 8 => 270,
                _ => 0,
            };
        }

        public static bool IsSupportedFileType(MagickFormat? format)
        {
            if (format is null)
                return false;
            return format switch
            {
                MagickFormat.Avi
                or MagickFormat.Flv
                or MagickFormat.M2v
                or MagickFormat.M4v
                or MagickFormat.Mkv
                or MagickFormat.Mov
                or MagickFormat.Mp4
                or MagickFormat.Mpeg
                or MagickFormat.Mpg
                or MagickFormat.Pdf
                or MagickFormat.Wmv
                or MagickFormat.WebM
                or MagickFormat.Text
                or MagickFormat.Txt
                or MagickFormat.Json
                or MagickFormat.Htm
                or MagickFormat.Html => false,
                _ => true,
            };
        }

        /// <summary>
        /// Checks if file is supported by checking the extension.
        /// This is done instead of getting the actual MagickImageInfo to avoid a performance hit when used in loops.
        /// </summary>
        public static bool IsSupportedFileType(string path)
        {
            // Checks via extension instead of MagickImageInfo to avoid performance hit
            var formatInfo = MagickFormatInfo.Create(path);
            if (formatInfo is null)
                return false;
            return IsSupportedFileType(formatInfo.Format);
        }

        /// <summary>ImageMagick formats excluded from the file types list.</summary>
        private static readonly HashSet<string> ExcludedFormats = Formats(
            // Raw pixel/channel data (with no headers)
            "a b c g k m o r y bgr bgra bgro cmyk cmyka gray graya rgb rgb565 rgba rgbo ycbcr",
            "ycbcra yuv uyvy pal bayer bayera mono group4 raw",
            // Built-in images, generators and URL/protocol handlers
            "canvas caption clip clipboard data file fractal ftp gradient hald http https inline",
            "label map mask null pattern plasma radialgradient screenshot stegano strimg tile xc",
            "pango ftxt",
            // Extensions that start with a number
            "threefr threeg2 threegp",
            // Scripts, metadata, LUTs and renderer names
            "msl mvg cube c2pa dcraw msvg rsvg",
            // Write variant format
            "bmp2 bmp3 gif87 png00 png8 png24 png32 png48 png64 tiff64 ept2 ept3 dxt1 dxt5",
            // Documents and PostScript
            "ai epdf epi eps epsf epsi ept pcl pdfa pocketmod ps xps",
            // Fonts
            "dfont otf pfa pfb ttc ttf",
            // Extensions mainly used by other programs (screensavers, debug symbols, etc)
            "scr pdb vst mat"
        );

        private static HashSet<string> Formats(params string[] lists) =>
            [.. lists.SelectMany(list => list.Split(' '))];

        /// <summary>The file extensions vimage supports. Used by the settings app for file associations.</summary>
        public static List<FileTypeInfo> GetSupportedFileTypes() =>
            [
                .. MagickNET
                    .SupportedFormats.Where(info =>
                        info.SupportsReading
                        && IsSupportedFileType(info.Format)
                        && !ExcludedFormats.Contains(info.Format.ToString().ToLowerInvariant())
                    )
                    .Select(info => new FileTypeInfo(
                        "." + info.Format.ToString().ToLowerInvariant(),
                        info.Description ?? ""
                    ))
                    .Where(type => IsSupportedFileType("file" + type.Extension))
                    .DistinctBy(type => type.Extension)
                    .OrderBy(type => type.Extension, StringComparer.Ordinal),
            ];

        /// <param name="info">The file's info from <see cref="GetMagickImageInfo"/> (passed in so the file is only read once).</param>
        public static bool IsAnimatedImage(string path, MagickImageInfo? info)
        {
            if (info is null)
                return false;

            if (info.Format == MagickFormat.Png || info.Format == MagickFormat.APng)
            {
                return IsAnimatedPng(path);
            }

            if (info.Format == MagickFormat.Avif)
                return IsAnimatedAvif(path);

            var validFormat = info.Format switch
            {
                MagickFormat.Gif or MagickFormat.Gif87 or MagickFormat.Mng or MagickFormat.WebP =>
                    true,
                _ => false,
            };
            if (!validFormat)
                return false;

            using var collection = new MagickImageCollection();
            try
            {
                collection.Ping(path);
            }
            catch (MagickCorruptImageErrorException)
            {
                return false;
            }
            return collection.Count > 1;
        }

        private static bool IsAnimatedPng(string path)
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);

            // skip PNG signature
            br.BaseStream.Seek(8, SeekOrigin.Begin);

            while (br.BaseStream.Position + 8 <= br.BaseStream.Length)
            {
                var lengthBytes = br.ReadBytes(4);
                if (lengthBytes.Length < 4)
                    break;

                var typeBytes = br.ReadBytes(4);
                if (typeBytes.Length < 4)
                    break;

                var type = Encoding.ASCII.GetString(typeBytes);

                if (type == "acTL")
                    return true; // APNG detected

                if (type == "IDAT" || type == "IEND")
                    break; // no animation info before first image data

                // skip chunk data + CRC
                uint length = (uint)(
                    (lengthBytes[0] << 24)
                    | (lengthBytes[1] << 16)
                    | (lengthBytes[2] << 8)
                    | lengthBytes[3]
                );
                br.BaseStream.Seek(length + 4, SeekOrigin.Current);
            }

            return false;
        }

        /// <summary>Checks if the given file is an animated AVIF image.</summary>
        private static bool IsAnimatedAvif(string path)
        {
            // ftyp box: [size][ftyp][major brand][minor version][compatible brands...]
            var header = new byte[256];
            int read;
            using (var fs = File.OpenRead(path))
                read = fs.ReadAtLeast(header, header.Length, false);

            if (read < 16 || Encoding.ASCII.GetString(header, 4, 4) != "ftyp")
                return false;

            uint size = (uint)(
                (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3]
            );
            int majorBrandOffset = 8;
            int end;
            if (size == 1)
            {
                // 64-bit largesize follows the box type
                if (read < 24)
                    return false;
                ulong largeSize = 0;
                for (int i = 8; i < 16; i++)
                    largeSize = (largeSize << 8) | header[i];
                majorBrandOffset = 16;
                end = largeSize < (ulong)read ? (int)largeSize : read;
            }
            else if (size < 16)
                end = read; // 0 = box extends to end of file
            else
                end = size < (uint)read ? (int)size : read;

            if (Encoding.ASCII.GetString(header, majorBrandOffset, 4) == "avis")
                return true;
            for (int i = majorBrandOffset + 8; i + 4 <= end; i += 4)
            {
                if (Encoding.ASCII.GetString(header, i, 4) == "avis")
                    return true;
            }
            return false;
        }
    }
}
