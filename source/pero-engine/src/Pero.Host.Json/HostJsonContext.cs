using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pero.Host.Json.Contracts;

namespace Pero.Host.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(HostInitializeRequestDto))]
[JsonSerializable(typeof(HostInitializeResponseDto))]
[JsonSerializable(typeof(HostAnalyzeRequestDto))]
[JsonSerializable(typeof(HostAnalyzeResponseDto))]
[JsonSerializable(typeof(HostIncrementalAnalyzeRequestDto))]
[JsonSerializable(typeof(HostIncrementalAnalyzeResponseDto))]
[JsonSerializable(typeof(HostInspectRequestDto))]
[JsonSerializable(typeof(HostInspectResponseDto))]
[JsonSerializable(typeof(HostLookupWordRequestDto))]
[JsonSerializable(typeof(HostLookupWordResponseDto))]
[JsonSerializable(typeof(HostCatalogResponseDto))]
[JsonSerializable(typeof(HostUserLexiconRequestDto))]
[JsonSerializable(typeof(HostUserLexiconResponseDto))]
internal sealed partial class HostJsonContext : JsonSerializerContext
{
    public static JsonSerializerOptions RelaxedOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = Default
    };

    public static HostJsonContext RelaxedContext { get; } = new(RelaxedOptions);
}
