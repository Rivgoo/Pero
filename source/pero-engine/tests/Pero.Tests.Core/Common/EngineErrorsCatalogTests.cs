using Pero.Core.Common.Errors;

namespace Pero.Tests.Core.Common;

public sealed class EngineErrorsCatalogTests
{
    public static TheoryData<Func<Error>, string, ErrorType> SimpleCatalogEntries => new()
    {
        { () => EngineErrors.InvalidLanguageCode("xx_BAD"), "Language.InvalidCode", ErrorType.Validation },
        { () => EngineErrors.LanguageNotSupported("fr-FR"), "Language.NotSupported", ErrorType.NotFound },
        { () => EngineErrors.LanguageNotInitialized("uk-UA"), "Language.NotInitialized", ErrorType.NotInitialized },
        { () => EngineErrors.DuplicateLanguagePack("uk-UA"), "Language.DuplicatePack", ErrorType.Conflict },
        { () => EngineErrors.MissingResource("uk_UA.perodic"), "Resource.Missing", ErrorType.ResourceUnavailable },
        { () => EngineErrors.ResourceReadFailed("uk_UA.perodic", "eof"), "Resource.ReadFailed", ErrorType.ResourceUnavailable },
        { () => EngineErrors.CorruptedBinary("dict.perodic", "bad magic"), "Format.CorruptedBinary", ErrorType.Format },
        { () => EngineErrors.UnsupportedBinaryVersion("dict.perodic", 1, 2), "Format.UnsupportedVersion", ErrorType.Format },
        { () => EngineErrors.ChecksumMismatch("dict.perodic", 0x11223344u, 0xAABBCCDDu), "Format.ChecksumMismatch", ErrorType.Format },
        { () => EngineErrors.InvalidAssetSchema("artifacts.json", "bad key"), "Format.InvalidAssetSchema", ErrorType.Format },
        { () => EngineErrors.InvalidPipelineConfiguration("missing lexer"), "Pipeline.InvalidConfiguration", ErrorType.Validation },
        { () => EngineErrors.WordNotFound("абра", "uk-UA"), "Lexicon.WordNotFound", ErrorType.NotFound },
        { () => EngineErrors.LemmaNotFound("абра", "uk-UA"), "Lexicon.LemmaNotFound", ErrorType.NotFound },
        { EngineErrors.AnalysisCancelled, "Engine.AnalysisCancelled", ErrorType.Cancelled },
        { () => EngineErrors.ExecutionTimeout("Regex", 50.0), "Engine.ExecutionTimeout", ErrorType.Timeout },
        { EngineErrors.EngineDisposed, "Engine.Disposed", ErrorType.NotInitialized },
        { () => EngineErrors.InternalFailure("boom"), "Engine.InternalFailure", ErrorType.Failure }
    };

    [Theory]
    [MemberData(nameof(SimpleCatalogEntries))]
    public void CatalogFactories_ProduceExactCodeAndErrorType(
        Func<Error> factory,
        string expectedCode,
        ErrorType expectedType)
    {
        Error error = factory();

        error.Code.Should().Be(expectedCode);
        error.ErrorType.Should().Be(expectedType);
        error.Description.Should().NotBeNullOrWhiteSpace();
        error.Description.Should().NotContain("{0}").And.NotContain("{1}");
    }

    [Fact]
    public void ParameterizedCatalogErrors_ExposeStructuredMetadataParameters()
    {
        Error crc = EngineErrors.ChecksumMismatch("uk_UA.perodic", 0x0A0B0C0Du, 0x01020304u);
        crc.Description.Should().Contain("0x0A0B0C0D").And.Contain("0x01020304");
        crc.Parameters.Should().NotBeNull();
        crc.Parameters!.Should().ContainKey("expectedCrc").And.ContainKey("actualCrc");
        crc.Parameters["expectedCrc"].Should().Be(0x0A0B0C0Du);
        crc.Parameters["actualCrc"].Should().Be(0x01020304u);

        Error version = EngineErrors.UnsupportedBinaryVersion("uk_UA.perongram", 1, 2);
        version.Description.Should().Contain("uk_UA.perongram").And.Contain("version 1").And.Contain("version 2");
        version.Parameters.Should().NotBeNull();
        version.Parameters!.Should().ContainKey("actualVersion").And.ContainKey("expectedVersion");
        version.Parameters["actualVersion"].Should().Be(1);
        version.Parameters["expectedVersion"].Should().Be(2);

        Error timeout = EngineErrors.ExecutionTimeout("SafeCodeBlockDetector", 50.5);
        timeout.Description.Should().Contain("SafeCodeBlockDetector").And.Contain("50.5");
        timeout.Parameters.Should().NotBeNull();
        timeout.Parameters!.Should().ContainKey("component").And.ContainKey("timeoutMs");
        timeout.Parameters["component"].Should().Be("SafeCodeBlockDetector");
        timeout.Parameters["timeoutMs"].Should().Be(50.5);
    }
}
