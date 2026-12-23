using System.Text.Json.Serialization;

namespace vimage.Common
{
    /// <summary>
    /// Generates the code for reading/writing the config and file types JSON when compiling.
    /// Faster than using reflection when vimage opens.
    /// </summary>
    [JsonSourceGenerationOptions(
        WriteIndented = true,
        IncludeFields = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    )]
    [JsonSerializable(typeof(Config))]
    [JsonSerializable(typeof(List<FileTypeInfo>))]
    internal sealed partial class JsonContext : JsonSerializerContext;
}
