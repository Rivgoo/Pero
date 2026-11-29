using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Engine.PreTokenization;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Data.PreTokenization;
using Pero.Testing.Shared.Loaders;

namespace Pero.Tests.Engine.PreTokenization;

public sealed class DetectorPipelinePreTokenizerTests
{
    private readonly DetectorPipelinePreTokenizer _preTokenizer = new(PreTokenizationOptions.CreateDefault());

    public static TheoryData<PreTokenizationTestCase, string> EntityCases =>
        LoadCases("TestCases/PreTokenization/StandardEntitiesTests.json");

    public static TheoryData<PreTokenizationTestCase, string> CodeCases =>
        LoadCases("TestCases/PreTokenization/CodeDetectionTests.json");

    public static TheoryData<PreTokenizationTestCase, string> NegativeCodeCases =>
        LoadCases("TestCases/PreTokenization/CodeNegativeAndAdversarialTests.json");

    [Theory]
    [MemberData(nameof(EntityCases))]
    [MemberData(nameof(CodeCases))]
    [MemberData(nameof(NegativeCodeCases))]
    public void Scan_PreTokenizationSuites_ProduceExactNonOverlappingOrderedFragments(
        PreTokenizationTestCase testCase,
        string fileName)
    {
        IReadOnlyList<TextFragment> actual = _preTokenizer.Scan(testCase.Input);

        actual.Should().HaveSameCount(
            testCase.Expected,
            $"File '{fileName}', Case '{testCase.Name}': fragment count mismatch. Actual: {string.Join(", ", actual.Select(static f => $"[{f.Kind}:{f.EntityKind}] '{f.Text}'"))}");

        for (int i = 0; i < actual.Count; i++)
        {
            TextFragment frag = actual[i];
            ExpectedFragment exp = testCase.Expected[i];

            Enum.TryParse(exp.Kind, ignoreCase: true, out FragmentKind expectedKind).Should().BeTrue();
            Enum.TryParse(exp.EntityKind, ignoreCase: true, out EntityKind expectedEntity).Should().BeTrue();

            frag.Kind.Should().Be(expectedKind, $"{testCase.Name} fragment {i} Kind");
            frag.EntityKind.Should().Be(expectedEntity, $"{testCase.Name} fragment {i} EntityKind");
            frag.Text.Should().Be(exp.Text, $"{testCase.Name} fragment {i} Text");
            frag.Span.Start.Should().Be(exp.Start, $"{testCase.Name} fragment {i} Start");
            frag.Span.Length.Should().Be(exp.Length, $"{testCase.Name} fragment {i} Length");
        }
    }

    [Fact]
    public void Scan_EmptyOrNoDetectorsOrCancelled_HandlesEdgeCasesProperly()
    {
        _preTokenizer.Scan(string.Empty).Should().BeEmpty();

        var emptyDetectorPipeline = new DetectorPipelinePreTokenizer(new PreTokenizationOptions([]));
        IReadOnlyList<TextFragment> prose = emptyDetectorPipeline.Scan("https://example.com");
        prose.Should().ContainSingle().Which.Kind.Should().Be(FragmentKind.Prose);

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Action cancelled = () => _preTokenizer.Scan("Hello https://pero.ua", cts.Token);
        cancelled.Should().ThrowExactly<OperationCanceledException>();
    }

    private static TheoryData<PreTokenizationTestCase, string> LoadCases(string relativeFilePath)
    {
        PreTokenizationTestSuite suite = JsonLoader.LoadSingle<PreTokenizationTestSuite>(relativeFilePath);
        string fileName = Path.GetFileName(relativeFilePath);
        var data = new TheoryData<PreTokenizationTestCase, string>();

        foreach (PreTokenizationTestCase testCase in suite.Cases)
            data.Add(testCase, fileName);

        return data;
    }
}
