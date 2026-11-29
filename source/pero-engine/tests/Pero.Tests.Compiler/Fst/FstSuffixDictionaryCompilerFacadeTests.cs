using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class FstSuffixDictionaryCompilerFacadeTests
{
    private static readonly string[] _sampleDictionaryLines =
    [
        "книга книга noun:v_naz",
        "книги книга noun:v_rod",
        "badline",
        "читати читати verb:inf"
    ];

    [Fact]
    public void Compile_AllThreeOverloads_ProduceMatchingStatisticsAndProgressPhases()
    {
        var options = new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: true);
        var frequencies = new Dictionary<string, byte>(StringComparer.Ordinal) { ["книга"] = 25 };

        var compiler1 = CreateCompiler();
        using var out1 = new MemoryStream();
        FstBuildStatistics stats1 = compiler1.Compile(_sampleDictionaryLines, out1, options, frequencies).AssertSuccess();

        var compiler2 = CreateCompiler();
        var progress2 = new RecordingProgress<FstBuildProgress>();
        using var out2 = new MemoryStream();
        FstBuildStatistics stats2 = compiler2.Compile(
            _sampleDictionaryLines,
            out2,
            options,
            frequencies,
            progress2,
            totalInputBytes: 256).AssertSuccess();

        var compiler3 = CreateCompiler();
        var progress3 = new RecordingProgress<FstBuildProgress>();
        byte[] utf8Bytes = Encoding.UTF8.GetBytes(string.Join('\n', _sampleDictionaryLines));
        using var inputStream = new MemoryStream(utf8Bytes);
        using var out3 = new MemoryStream();
        FstBuildStatistics stats3 = compiler3.Compile(
            inputStream,
            out3,
            options,
            frequencies,
            progress3).AssertSuccess();

        foreach (FstBuildStatistics stats in new[] { stats1, stats2, stats3 })
        {
            stats.Language.Should().Be(LanguageCode.UkUa);
            stats.EntryCount.Should().Be(3u);
            stats.LemmaCount.Should().Be(2u);
            stats.SkippedLinesCount.Should().Be(1);
            stats.ForwardFstBytes.Should().BeGreaterThan(0);
            stats.LemmaFstBytes.Should().BeGreaterThan(0);
            stats.PayloadCrc32.Should().Be(stats1.PayloadCrc32);
            stats.ForwardNodesCount.Should().BeGreaterThan(0);
            stats.LemmaNodesCount.Should().BeGreaterThan(0);
            stats.Elapsed.Should().BeGreaterThanOrEqualTo(TimeSpan.Zero);
        }

        progress2.Reports[^1].Phase.Should().Be(FstBuildPhase.Completed);
        progress3.Reports[^1].Phase.Should().Be(FstBuildPhase.Completed);
        out2.ToArray().Should().Equal(out1.ToArray());
    }

    [Fact]
    public void Compile_HandlesErrorsIoFailuresAndCancellationCleanly()
    {
        FstSuffixDictionaryCompilerFacade compiler = CreateCompiler();
        var options = new FstBuildOptions(LanguageCode.UkUa, skipMalformedLines: false);

        using (var ms = new MemoryStream())
            compiler.Compile(["bad"], ms, options).AssertFailure(ErrorType.Format, "Compiler.MalformedDictionaryLine");

        using (var ms = new MemoryStream())
            compiler.Compile([], ms, new FstBuildOptions(LanguageCode.UkUa)).AssertFailure(ErrorType.Validation, "Compiler.EmptyDictionarySource");

        using (var nonWritable = new NonWritableStream())
            compiler.Compile(["a a noun"], nonWritable, new FstBuildOptions(LanguageCode.UkUa)).AssertFailure(ErrorType.Validation, "Compiler.NonWritableStream");

        using (var throwing = new ThrowingWriteStream())
            compiler.Compile(["a a noun"], throwing, new FstBuildOptions(LanguageCode.UkUa)).AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using (var ms = new MemoryStream())
            compiler.Compile(["a a noun"], ms, new FstBuildOptions(LanguageCode.UkUa), cancellationToken: cts.Token)
                .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    private static FstSuffixDictionaryCompilerFacade CreateCompiler() =>
        new(new FstSuffixDictionaryParser(new StubMorphologyCompilerPlugin()), new FstSerializer());
}
