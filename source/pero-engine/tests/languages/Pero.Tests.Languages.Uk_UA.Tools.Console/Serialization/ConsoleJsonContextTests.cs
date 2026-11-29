using System.Text.Json;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Serialization;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Serialization;

public sealed class ConsoleJsonContextTests
{
    [Fact]
    public void RelaxedOptions_SerializesCyrillicLiterallyWithoutUnicodeEscapesAndRoundTripsSuite()
    {
        var suite = new SpellingTestSuite
        {
            Cases =
            [
                new SpellingTestCase
                {
                    Name = "Омогліф | книга",
                    Input = "Це цікава кнuга про ґудзик.",
                    Expected = "книга"
                }
            ]
        };

        string json = JsonSerializer.Serialize(suite, ConsoleJsonContext.RelaxedOptions);

        json.Should().Contain("\"cases\":");
        json.Should().Contain("Омогліф | книга");
        json.Should().Contain("ґудзик");
        json.Should().NotContain("\\u043");

        SpellingTestSuite? restored = JsonSerializer.Deserialize(json, ConsoleJsonContext.Default.SpellingTestSuite);
        restored.Should().NotBeNull();
        restored!.Cases.Should().ContainSingle();
        restored.Cases[0].Name.Should().Be("Омогліф | книга");
        restored.Cases[0].Expected.Should().Be("книга");
    }

    [Fact]
    public void DefaultContext_RoundTripsFrequencyCachePayloadAndDictionary()
    {
        var frequencies = new Dictionary<string, byte>(StringComparer.OrdinalIgnoreCase)
        {
            ["україна"] = 31,
            ["м'яч"] = 18
        };

        string dictJson = JsonSerializer.Serialize(frequencies, ConsoleJsonContext.Default.DictionaryStringByte);
        Dictionary<string, byte>? restoredDict = JsonSerializer.Deserialize(
            dictJson,
            ConsoleJsonContext.Default.DictionaryStringByte);

        restoredDict.Should().NotBeNull();
        restoredDict!["україна"].Should().Be(31);
        restoredDict["м'яч"].Should().Be(18);
    }
}
