using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Formats.Hashing;
using Pero.Testing.Shared.Assertions;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Ngrams;

public sealed class NgramCounterTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));
    private readonly NgramCounter _counter = new();

    public NgramCounterTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void ProcessFile_StrictWordContiguousVsSentenceBoundaryOnly_HandlesCommasTerminatorsDigitsAndOov()
    {
        string filePath = Path.Combine(_tempRoot, "corpus.txt");
        File.WriteAllText(
            filePath,
            "У цьому, році\n'книга' -- і -слово- невідоме слово друга\nУ цьому. Році\nУ 2026 році");

        var vocabulary = new HashSet<string>(StringComparer.Ordinal)
        {
            "у", "цьому", "році", "книга", "і", "слово", "друга"
        };

        var strictBigrams = new Dictionary<ulong, int>();
        var strictTrigrams = new Dictionary<ulong, int>();
        var strictOptions = new NgramCounterOptions(CultureInfo.GetCultureInfo("uk-UA"), true, NgramBoundaryMode.StrictWordContiguous);

        long strictTokens = _counter.ProcessFile(
            filePath,
            w => vocabulary.Contains(w.ToString()),
            strictBigrams,
            strictTrigrams,
            strictOptions).AssertSuccess();

        // 3 + 5 + 3 + 2 = 13 valid known words across the 4 lines
        strictTokens.Should().Be(13L);
        strictBigrams.Should().ContainKey(NgramHasher.HashBigram("у".AsSpan(), "цьому".AsSpan()));
        strictBigrams.Should().NotContainKey(NgramHasher.HashBigram("цьому".AsSpan(), "році".AsSpan()));
        strictBigrams.Should().ContainKey(NgramHasher.HashBigram("слово".AsSpan(), "друга".AsSpan()));
        strictBigrams.Should().NotContainKey(NgramHasher.HashBigram("і".AsSpan(), "слово".AsSpan()));
        strictBigrams.Should().NotContainKey(NgramHasher.HashBigram("слово".AsSpan(), "слово".AsSpan()));
        strictTrigrams.Should().BeEmpty();

        // SentenceBoundaryOnly bridges comma "," in "У цьому, році" -> produces trigram ("у", "цьому", "році")!
        var sentenceBigrams = new Dictionary<ulong, int>();
        var sentenceTrigrams = new Dictionary<ulong, int>();
        var sentenceOptions = new NgramCounterOptions(CultureInfo.GetCultureInfo("uk-UA"), true, NgramBoundaryMode.SentenceBoundaryOnly);

        _counter.ProcessFile(
            filePath,
            w => vocabulary.Contains(w.ToString()),
            sentenceBigrams,
            sentenceTrigrams,
            sentenceOptions).AssertSuccess();

        sentenceBigrams[NgramHasher.HashBigram("цьому".AsSpan(), "році".AsSpan())].Should().Be(1);
        sentenceTrigrams[NgramHasher.HashTrigram("у".AsSpan(), "цьому".AsSpan(), "році".AsSpan())].Should().Be(1);
        sentenceBigrams.Should().NotContainKey(NgramHasher.HashBigram("і".AsSpan(), "слово".AsSpan()));
    }

    [Fact]
    public void ProcessFile_ApostropheNormalizationAndOversizedTokenOverflow_WorkSafely()
    {
        string filePath = Path.Combine(_tempRoot, "edge.txt");
        string oversizedToken = new('а', 270);
        File.WriteAllText(
            filePath,
            $"М’ЯЧ коштує дорого\nслово {oversizedToken} книга коштує");

        var vocab = new HashSet<string>(StringComparer.Ordinal) { "м'яч", "м’яч", "слово", "книга", "коштує", "дорого" };

        var biNormalized = new Dictionary<ulong, int>();
        var triNormalized = new Dictionary<ulong, int>();
        _counter.ProcessFile(
            filePath,
            w => vocab.Contains(w.ToString()),
            biNormalized,
            triNormalized,
            new NgramCounterOptions(CultureInfo.GetCultureInfo("uk-UA"), NormalizeApostrophes: true)).AssertSuccess();

        biNormalized.Should().ContainKey(NgramHasher.HashBigram("м'яч".AsSpan(), "коштує".AsSpan()));
        biNormalized.Should().NotContainKey(NgramHasher.HashBigram("м’яч".AsSpan(), "коштує".AsSpan()));
        biNormalized.Should().NotContainKey(NgramHasher.HashBigram("слово".AsSpan(), "книга".AsSpan()));
        biNormalized.Should().ContainKey(NgramHasher.HashBigram("книга".AsSpan(), "коштує".AsSpan()));

        var biRaw = new Dictionary<ulong, int>();
        var triRaw = new Dictionary<ulong, int>();
        _counter.ProcessFile(
            filePath,
            w => vocab.Contains(w.ToString()),
            biRaw,
            triRaw,
            new NgramCounterOptions(CultureInfo.GetCultureInfo("uk-UA"), NormalizeApostrophes: false)).AssertSuccess();

        biRaw.Should().ContainKey(NgramHasher.HashBigram("м’яч".AsSpan(), "коштує".AsSpan()));
        biRaw.Should().NotContainKey(NgramHasher.HashBigram("м'яч".AsSpan(), "коштує".AsSpan()));
    }

    [Fact]
    public void ProcessFileDetailed_ReportsExactBytesAndHandlesMissingFileAndCancellation()
    {
        string largeFile = Path.Combine(_tempRoot, "large.txt");
        var sb = new StringBuilder();
        for (int i = 0; i < 8_500; i++)
            sb.AppendLine("слово книга слово книга слово книга слово книга слово книга");

        File.WriteAllText(largeFile, sb.ToString());
        long expectedLength = new FileInfo(largeFile).Length;
        expectedLength.Should().BeGreaterThan(512 * 1024);

        long deltaSum = 0;
        var bigrams = new Dictionary<ulong, int>();
        var trigrams = new Dictionary<ulong, int>();

        NgramFileCountResult res = _counter.ProcessFileDetailed(
            largeFile,
            static _ => true,
            bigrams,
            trigrams,
            onBytesDelta: delta => deltaSum += delta).AssertSuccess();

        res.BytesProcessed.Should().Be(expectedLength);
        deltaSum.Should().Be(expectedLength);
        res.ValidTokens.Should().Be(85_000L);

        // Missing file -> Compiler.IoFailure
        _counter.ProcessFile(
            Path.Combine(_tempRoot, "missing.txt"),
            static _ => true,
            bigrams,
            trigrams)
            .AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");

        // Cancellation hits at line 4096 inside 8500-line file
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _counter.ProcessFileDetailed(largeFile, static _ => true, bigrams, trigrams, cancellationToken: cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
