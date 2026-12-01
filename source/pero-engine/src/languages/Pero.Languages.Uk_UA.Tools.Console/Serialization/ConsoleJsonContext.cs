using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pero.Languages.Uk_UA.Tools.Console.Models;

namespace Pero.Languages.Uk_UA.Tools.Console.Serialization;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, byte>))]
[JsonSerializable(typeof(FrequencyCachePayload))]
[JsonSerializable(typeof(SpellingTestSuite))]
[JsonSerializable(typeof(GeneratedTypoBenchmarkSuite))]
[JsonSerializable(typeof(GeneratedNegativeImmunitySuite))]
internal sealed partial class ConsoleJsonContext : JsonSerializerContext
{
    public static JsonSerializerOptions RelaxedOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = Default
    };

    public static ConsoleJsonContext RelaxedContext { get; } = new(RelaxedOptions);
}
