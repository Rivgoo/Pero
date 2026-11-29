using System.Collections;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Languages.Uk_UA.Tools.Console.Models;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class CorpusAnalyzerTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));
    private readonly CorpusAnalyzer _analyzer = new();

    public CorpusAnalyzerTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void Analyze_EmptyCorpusOrNullPaths_ReturnsExpectedErrors()
    {
        ((Action)(() => _ = _analyzer.Analyze(null!))).Should().ThrowExactly<ArgumentNullException>();

        _analyzer.Analyze([]).AssertFailure(ErrorType.Validation, "Compiler.EmptyCorpus");
    }

    [Fact]
    public void Analyze_MultiFileParallelCounting_RespectsWhitelistApostrophesJoinerTrimmingAndOversizedTokens()
    {
        string file1 = Path.Combine(_tempRoot, "c1.txt");
        string file2 = Path.Combine(_tempRoot, "c2.txt");
        string oversized = new('а', 270);
        string truncated256 = new('а', 256);

        File.WriteAllText(file1, "М’яч 'книга- --- по-українськи невідоме " + oversized);
        File.WriteAllText(file2, "мʼяч КНИГА м'яч 123 по-українськи");

        var hashSetAllowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "м'яч",
            "книга",
            "по-українськи",
            truncated256
        };

        IReadOnlyDictionary<string, long> counts = _analyzer.Analyze(
            [file1, file2],
            hashSetAllowed,
            normalizeApostrophes: true,
            maxDegreeOfParallelism: 2).AssertSuccess();

        counts["м'яч"].Should().Be(3L);
        counts["книга"].Should().Be(2L);
        counts["по-українськи"].Should().Be(2L);
        counts[truncated256].Should().Be(1L);
        counts.Should().NotContainKey("невідоме");

        // Fallback non-HashSet IReadOnlySet<string> + preserved typographic apostrophes
        IReadOnlySet<string> customSet = new CustomReadOnlySet(["м’яч", "мʼяч", "м'яч"]);
        IReadOnlyDictionary<string, long> rawApostrophes = _analyzer.Analyze(
            [file1, file2],
            customSet,
            normalizeApostrophes: false,
            maxDegreeOfParallelism: 1).AssertSuccess();

        rawApostrophes["м’яч"].Should().Be(1L);
        rawApostrophes["мʼяч"].Should().Be(1L);
        rawApostrophes["м'яч"].Should().Be(1L);
    }

    [Fact]
    public void Analyze_ReportsIntraFileByteProgress_AndHandlesMissingFileAndCancellation()
    {
        string largeFile = Path.Combine(_tempRoot, "large_corpus.txt");
        var sb = new StringBuilder();
        for (int i = 0; i < 8_500; i++)
            sb.AppendLine("слово книга слово книга слово книга слово книга слово книга");

        File.WriteAllText(largeFile, sb.ToString());
        long totalBytes = new FileInfo(largeFile).Length;
        totalBytes.Should().BeGreaterThan(512 * 1024);

        var reports = new List<CorpusProgress>();
        var syncProgress = new SyncProgress<CorpusProgress>(p => reports.Add(p));

        IReadOnlyDictionary<string, long> result = _analyzer.Analyze(
            [largeFile],
            allowedWords: null,
            normalizeApostrophes: true,
            maxDegreeOfParallelism: 1,
            syncProgress).AssertSuccess();

        result["слово"].Should().Be(42_500L);
        result["книга"].Should().Be(42_500L);
        reports.Count.Should().BeGreaterThanOrEqualTo(3);
        reports[^1].ProcessedFiles.Should().Be(1);
        reports[^1].TotalFiles.Should().Be(1);
        reports[^1].ProcessedBytes.Should().Be(totalBytes);

        // Missing file -> Compiler.IoFailure
        _analyzer.Analyze([Path.Combine(_tempRoot, "missing.txt")])
            .AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");

        // Cancellation
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _analyzer.Analyze([largeFile], cancellationToken: cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }

    private sealed class SyncProgress<T>(Action<T> onReport) : IProgress<T>
    {
        public void Report(T value) => onReport(value);
    }

    private sealed class CustomReadOnlySet(IEnumerable<string> items) : IReadOnlySet<string>
    {
        private readonly HashSet<string> _inner = new(items, StringComparer.OrdinalIgnoreCase);

        public int Count => _inner.Count;
        public bool Contains(string item) => _inner.Contains(item);
        public bool IsProperSubsetOf(IEnumerable<string> other) => _inner.IsProperSubsetOf(other);
        public bool IsProperSupersetOf(IEnumerable<string> other) => _inner.IsProperSupersetOf(other);
        public bool IsSubsetOf(IEnumerable<string> other) => _inner.IsSubsetOf(other);
        public bool IsSupersetOf(IEnumerable<string> other) => _inner.IsSupersetOf(other);
        public bool Overlaps(IEnumerable<string> other) => _inner.Overlaps(other);
        public bool SetEquals(IEnumerable<string> other) => _inner.SetEquals(other);
        public IEnumerator<string> GetEnumerator() => _inner.GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
