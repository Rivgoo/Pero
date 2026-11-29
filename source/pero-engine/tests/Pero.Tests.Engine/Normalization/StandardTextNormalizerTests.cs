using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Lexing;
using Pero.Engine.Normalization;
using Pero.Engine.PreTokenization;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Loaders;

namespace Pero.Tests.Engine.Normalization;

public sealed class StandardTextNormalizerTests
{
    private readonly StandardTextNormalizer _normalizer = new();

    public static TheoryData<object[]> PtfCases
    {
        get
        {
            var data = new TheoryData<object[]>();
            foreach (object[] entry in PtfLoader.Load("TestCases/Normalization"))
                data.Add(entry);

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(PtfCases))]
    public void Normalize_PtfStressCases_MatchExpectedOutputAndPreserveSourceMapInvariants(object[] row)
    {
        string input = (string)row[0];
        string expected = (string)row[1];
        string caseName = (string)row[2];

        var source = new SourceText(input);
        NormalizedTextResult result = _normalizer.Normalize(source);

        result.NormalizedText.Should().Be(expected, $"PTF case '{caseName}' failed.");
        SourceMapVerifier.VerifyInvariants(source, result.NormalizedText, result.SourceMap);
    }

    [Fact]
    public void Normalize_CleanNfcInput_ReturnsOriginalStringReferenceAndIdentitySourceMap()
    {
        const string clean = "Чистий український текст без спецсимволів: 123 — добре!";
        var source = new SourceText(clean);

        NormalizedTextResult result = _normalizer.Normalize(source);

        ReferenceEquals(result.NormalizedText, clean).Should().BeTrue();
        result.SourceMap.IsIdentity.Should().BeTrue();
        result.SourceMap.Anchors.Should().BeEmpty();
    }

    [Fact]
    public void Normalize_MixedDirtyCharactersAndDecomposedNfc_SupportsLosslessTokenRoundTrip()
    {
        const string raw = "\uFEFFПр\u00ADивт\u00A0, \u200BИ\u0306осип\u2060!";
        var source = new SourceText(raw);

        NormalizedTextResult result = _normalizer.Normalize(source);
        var preTokenizer = new DetectorPipelinePreTokenizer(PreTokenizationOptions.CreateDefault());
        var lexer = new FiniteStateLexer();

        IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(result.NormalizedText);
        IReadOnlyList<Token> tokens = lexer.Tokenize(fragments);

        SourceMapVerifier.VerifyTokenRoundTrip(source, result.NormalizedText, result.SourceMap, tokens, _normalizer);

        TextSpan rawTypoSpan = result.SourceMap.MapToRaw(tokens[0].Span);
        source.Slice(rawTypoSpan).Should().Be("Пр\u00ADивт");
    }

    [Fact]
    public void Normalize_UnpairedSurrogate_PreservesSafelyWithoutThrowing()
    {
        const string malformed = "А\uD800И\u0306";
        var source = new SourceText(malformed);

        NormalizedTextResult result = _normalizer.Normalize(source);

        result.NormalizedText.Should().Be("А\uD800Й");
        SourceMapVerifier.VerifyInvariants(source, result.NormalizedText, result.SourceMap);
    }

    [Fact]
    public void Normalize_NullSourceText_ThrowsArgumentNullException()
    {
        Action act = () => _ = _normalizer.Normalize(null!);
        act.Should().ThrowExactly<ArgumentNullException>().WithParameterName("sourceText");
    }
}
