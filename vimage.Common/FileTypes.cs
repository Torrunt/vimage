using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace vimage.Common
{
    /// <summary>A file type vimage can open.</summary>
    /// <param name="Extension">Lowercase with the leading dot (eg: ".png").</param>
    public sealed record FileTypeInfo(string Extension, string Description);

    /// <summary>
    /// The file types vimage supports.
    /// vimage.exe writes the full list (from ImageMagick) when run with "-listFileTypes"
    /// </summary>
    public static class FileTypes
    {
        /// <summary>Command line argument for vimage.exe to write the list of supported file types to a JSON file.</summary>
        public const string ListArgument = "-listFileTypes";

        /// <summary>The most commonly used file types to show at the top of the settings page.</summary>
        public static readonly string[] Common =
        [
            ".jpg",
            ".jpeg",
            ".png",
            ".gif",
            ".webp",
            ".avif",
            ".heic",
            ".heif",
            ".jxl",
            ".bmp",
            ".ico",
            ".svg",
            ".tif",
            ".tiff",
            ".psd",
            ".tga",
            ".dds",
            ".apng",
            ".qoi",
            ".cr2",
            ".cr3",
            ".nef",
            ".arw",
            ".dng",
        ];

        private static readonly JsonTypeInfo<List<FileTypeInfo>> JsonInfo = new JsonContext(
            new JsonSerializerOptions { WriteIndented = true }
        ).ListFileTypeInfo;

        public static void Save(string path, IEnumerable<FileTypeInfo> types) =>
            File.WriteAllText(path, JsonSerializer.Serialize([.. types], JsonInfo));

        public static List<FileTypeInfo>? Load(string path) =>
            JsonSerializer.Deserialize(File.ReadAllText(path), JsonInfo);
    }
}
