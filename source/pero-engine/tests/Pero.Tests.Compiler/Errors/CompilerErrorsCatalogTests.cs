using Pero.Core.Common.Errors;
using Pero.Tools.Compiler.Errors;

namespace Pero.Tests.Compiler.Errors;

public sealed class CompilerErrorsCatalogTests
{
    public static TheoryData<Func<Error>, string, ErrorType> SimpleCatalogEntries => new()
    {
        { CompilerErrors.EmptyDictionarySource, "Compiler.EmptyDictionarySource", ErrorType.Validation },
        { () => CompilerErrors.MalformedDictionaryLine(12, "bad"), "Compiler.MalformedDictionaryLine", ErrorType.Format },
        { () => CompilerErrors.CutLengthExceeded("form", 300, 255), "Compiler.CutLengthExceeded", ErrorType.Format },
        { () => CompilerErrors.SuffixLengthExceeded("suf", 260, 255), "Compiler.SuffixLengthExceeded", ErrorType.Format },
        { () => CompilerErrors.UnpairedSurrogateInSuffix("x"), "Compiler.UnpairedSurrogateInSuffix", ErrorType.Format },
        { () => CompilerErrors.RuleLimitExceeded("forward", 65_535), "Compiler.RuleLimitExceeded", ErrorType.Format },
        { () => CompilerErrors.ParadigmLimitExceeded(65_535), "Compiler.ParadigmLimitExceeded", ErrorType.Format },
        { () => CompilerErrors.TagLimitExceeded(65_535), "Compiler.TagLimitExceeded", ErrorType.Format },
        { () => CompilerErrors.NodeArcLimitExceeded(256, 255), "Compiler.NodeArcLimitExceeded", ErrorType.Format },
        { () => CompilerErrors.FstOffsetOverflow("Forward", 5_000_000_000L), "Compiler.FstOffsetOverflow", ErrorType.Format },
        { () => CompilerErrors.ForwardRuleListOverflow(70_000, 65_535), "Compiler.ForwardRuleListOverflow", ErrorType.Format },
        { () => CompilerErrors.ParadigmRuleListOverflow(70_000, 65_535), "Compiler.ParadigmRuleListOverflow", ErrorType.Format },
        { () => CompilerErrors.EmptyFstRoot("Lemma"), "Compiler.EmptyFstRoot", ErrorType.Format },
        { CompilerErrors.EmptyCorpus, "Compiler.EmptyCorpus", ErrorType.Validation },
        { CompilerErrors.NonReadableStream, "Compiler.NonReadableStream", ErrorType.Validation },
        { CompilerErrors.NonWritableStream, "Compiler.NonWritableStream", ErrorType.Validation },
        { () => CompilerErrors.IoFailure("Write", "disk full"), "Compiler.IoFailure", ErrorType.ResourceUnavailable }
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
    public void ParameterizedCatalogErrors_PopulateExpectedStructuredMetadata()
    {
        Error malformed = CompilerErrors.MalformedDictionaryLine(42, "word only");
        malformed.Description.Should().Contain("42").And.Contain("word only");
        malformed.Parameters.Should().NotBeNull();
        malformed.Parameters!["lineNumber"].Should().Be(42);
        malformed.Parameters["preview"].Should().Be("word only");

        Error cut = CompilerErrors.CutLengthExceeded("найпере...", 260, 255);
        cut.Description.Should().Contain("260").And.Contain("255");
        cut.Parameters.Should().NotBeNull();
        cut.Parameters!["cutLength"].Should().Be(260);
        cut.Parameters["maxCutLength"].Should().Be(255);

        Error arc = CompilerErrors.NodeArcLimitExceeded(256, 255);
        arc.Description.Should().Contain("256").And.Contain("255");
        arc.Parameters.Should().NotBeNull();
        arc.Parameters!["arcCount"].Should().Be(256);
        arc.Parameters["maxArcCount"].Should().Be(255);

        Error io = CompilerErrors.IoFailure("NgramWriteFinal", "denied");
        io.Description.Should().Contain("NgramWriteFinal").And.Contain("denied");
        io.Parameters.Should().NotBeNull();
        io.Parameters!["context"].Should().Be("NgramWriteFinal");
        io.Parameters["reason"].Should().Be("denied");
    }
}
