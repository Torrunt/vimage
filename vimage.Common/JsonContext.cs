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
    [JsonSerializable(typeof(List<TransitionConfig>))]
    internal sealed partial class JsonContext : JsonSerializerContext;

    /// <summary>Used to deserialize language json files.</summary>
    [JsonSourceGenerationOptions(
        ReadCommentHandling = System.Text.Json.JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    )]
    [JsonSerializable(typeof(Dictionary<string, string>))]
    internal sealed partial class LanguageJsonContext : JsonSerializerContext;
}
