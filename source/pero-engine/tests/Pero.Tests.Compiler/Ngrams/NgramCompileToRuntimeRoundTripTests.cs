using System.Globalization;
using System.Text;
using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;
using Pero.Testing.Shared.Fakes;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Ngrams;

public sealed class NgramCompileToRuntimeRoundTripTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));
    private readonly NgramBuilderFacade _facade;

    public NgramCompileToRuntimeRoundTripTests()
    {
        Directory.CreateDirectory(_tempRoot);
        _facade = new NgramBuilderFacade(new NgramCounter(), new NgramCompressor(), new RecordingPeroLogger());
    }

    [Fact]
    public async Task BuildThenLoadSyncAndAsync_Achieves100PercentBigramAndTrigramRecallIncludingUpperBit48Hashes()
    {
        var lexicon = new FakeMorphologicalLexicon<SyntheticMorphologyTag>(LanguageCode.UkUa);
        string[] vocab =
        [
            "у", "цьому", "році",
            "нове", "велике", "місто",
            "свіже", "гарне", "слово",
            "тихий", "вечір", "настає",
            "яскраве", "тепле", "сонце",
            "читати", "цікаву", "книгу"
        ];
        foreach (string w in vocab)
            lexicon.Add(w, w, new SyntheticMorphologyTag("word"), 20);

        (string W1, string W2, string W3)[] targetTrigrams =
        [
            ("у", "цьому", "році"),
            ("нове", "велике", "місто"),
            ("свіже", "гарне", "слово"),
            ("тихий", "вечір", "настає"),
            ("яскраве", "тепле", "сонце"),
            ("читати", "цікаву", "книгу")
        ];

        // Prove mathematically that at least one trigram exercises the legacy Defect 02 bits 48..49 bug path
        bool hasNonZeroUpperIntermediateBits = targetTrigrams.Any(static t =>
        {
            ulong intermediate = NgramHasher.Mix64(MurmurHash3.Hash(t.W1), MurmurHash3.Hash(t.W2));
            return ((intermediate >> 48) & 0b11UL) != 0UL;
        });
        hasNonZeroUpperIntermediateBits.Should().BeTrue("test suite must exercise intermediate Mix64 hashes with non-zero bits 48..49");

        string[] corpusFiles = CreateMultiFileCorpus(targetTrigrams);
        string outputPath = Path.Combine(_tempRoot, "model.perongram");
        string spillTempDir = Path.Combine(_tempRoot, "spill_tmp");
        var progress = new RecordingProgress<NgramBuildProgress>();

        var options = new NgramBuildOptions
        {
            Language = LanguageCode.UkUa,
            OutputPath = outputPath,
            TempDirectory = spillTempDir,
            MinBigramFrequency = 5,
            MinTrigramFrequency = 5,
            BoundaryMode = NgramBoundaryMode.StrictWordContiguous,
            QuantizationMode = NgramQuantizationMode.AdaptiveCorpusMax,
            MinAdaptiveMaxLog = 6.0d,
            MaxMemoryUsageBytes = 128L * 1024L * 1024L,
            MaxDegreeOfParallelism = 2,
            MaxOpenMergeStreams = 8,
            NormalizationCulture = CultureInfo.GetCultureInfo("uk-UA")
        };

        NgramBuildStatistics stats = _facade.Build(corpusFiles, lexicon, options, progress).AssertSuccess();

        stats.Language.Should().Be(LanguageCode.UkUa);
        stats.ProcessedFilesCount.Should().Be(corpusFiles.Length);
        stats.ValidTokensProcessed.Should().BeGreaterThan(0L);
        stats.SpilledChunksCount.Should().BeGreaterThan(0);
        stats.BigramCount.Should().BeGreaterThanOrEqualTo(12);
        stats.TrigramCount.Should().Be(6);
        stats.PayloadCrc32.Should().NotBe(0u);
        progress.Reports.Should().Contain(p => p.Phase == NgramBuildPhase.Completed);

        // Zero temporary .tmp artifacts may survive inside spillTempDir
        Directory.GetFiles(spillTempDir, "*.tmp").Should().BeEmpty();

        using var syncStream = File.OpenRead(outputPath);
        NgramLanguageModel syncModel = NgramLanguageModel.Load(syncStream, LanguageCode.UkUa).AssertSuccess();

        using var asyncStream = File.OpenRead(outputPath);
        NgramLanguageModel asyncModel = (await NgramLanguageModel.LoadAsync(asyncStream, LanguageCode.UkUa)).AssertSuccess();

        foreach (NgramLanguageModel model in new[] { syncModel, asyncModel })
        {
            model.Metadata.BigramCount.Should().Be(stats.BigramCount);
            model.Metadata.TrigramCount.Should().Be(stats.TrigramCount);
            model.Metadata.FormatVersion.Should().Be(2);

            foreach ((string w1, string w2, string w3) in targetTrigrams)
            {
                ulong h1 = MurmurHash3.Hash(w1);
                ulong h2 = MurmurHash3.Hash(w2);
                ulong h3 = MurmurHash3.Hash(w3);

                model.GetBigramScore(h1, h2).Should().BeGreaterThan(0);
                model.GetBigramScore(h2, h3).Should().BeGreaterThan(0);
                model.GetTrigramScore(h1, h2, h3).Should().BeGreaterThan(0, $"trigram ({w1}, {w2}, {w3}) must achieve 100% recall");
            }

            // Monotonic frequency check: ("у", "цьому", "році") appeared 40 times vs ("читати", "цікаву", "книгу") 6 times
            byte highScore = model.GetTrigramScore(MurmurHash3.Hash("у"), MurmurHash3.Hash("цьому"), MurmurHash3.Hash("році"));
            byte lowScore = model.GetTrigramScore(MurmurHash3.Hash("читати"), MurmurHash3.Hash("цікаву"), MurmurHash3.Hash("книгу"));
            highScore.Should().BeGreaterThan(lowScore);

            // Noise trigram with count < MinTrigramFrequency (appeared only twice) must be filtered out
            byte rareScore = model.GetTrigramScore(MurmurHash3.Hash("у"), MurmurHash3.Hash("нове"), MurmurHash3.Hash("місто"));
            rareScore.Should().Be(0);
        }
    }

    [Fact]
    public void Build_ValidationMissingCorpusWorkerIoErrorAndCancellation_FailCleanlyWithoutTempLeaks()
    {
        var validOptions = new NgramBuildOptions
        {
            Language = LanguageCode.UkUa,
            OutputPath = Path.Combine(_tempRoot, "fallback_dir", "out.perongram")
        };

        _facade.Build([], static _ => true, validOptions)
            .AssertFailure(ErrorType.Validation, "Compiler.EmptyCorpus");

        NgramBuildOptions invalidOptions = validOptions with { MinBigramFrequency = 0 };
        _facade.Build(["file.txt"], static _ => true, invalidOptions)
            .AssertValidationFailure(nameof(NgramBuildOptions.MinBigramFrequency));

        string existingFile = Path.Combine(_tempRoot, "ok.txt");
        File.WriteAllText(existingFile, "у цьому році");
        string missingFile = Path.Combine(_tempRoot, "missing.txt");

        _facade.Build([existingFile, missingFile], static _ => true, validOptions)
            .AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");

        using var cts = new CancellationTokenSource();
        cts.Cancel();
        _facade.Build([existingFile], static _ => true, validOptions, cancellationToken: cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");

        string defaultCacheDir = Path.Combine(_tempRoot, "fallback_dir", ".ngram_cache");
        if (Directory.Exists(defaultCacheDir))
            Directory.GetFiles(defaultCacheDir, "*.tmp").Should().BeEmpty();
    }

    private string[] CreateMultiFileCorpus((string W1, string W2, string W3)[] targetTrigrams)
    {
        var sb1 = new StringBuilder();
        var sb2 = new StringBuilder();

        // Trigram 0: 40 occurrences; Trigrams 1..4: 10 occurrences; Trigram 5: 6 occurrences; Rare noise: 2 occurrences
        for (int i = 0; i < 40; i++)
        {
            sb1.Append(targetTrigrams[0].W1)
               .Append(' ')
               .Append(targetTrigrams[0].W2)
               .Append(' ')
               .Append(targetTrigrams[0].W3)
               .AppendLine(".");
        }

        for (int t = 1; t <= 4; t++)
        {
            StringBuilder target = t % 2 == 0 ? sb1 : sb2;
            for (int i = 0; i < 10; i++)
            {
                target.Append(targetTrigrams[t].W1)
                      .Append(' ')
                      .Append(targetTrigrams[t].W2)
                      .Append(' ')
                      .Append(targetTrigrams[t].W3)
                      .AppendLine(".");
            }
        }

        for (int i = 0; i < 6; i++)
        {
            sb2.Append(targetTrigrams[5].W1)
               .Append(' ')
               .Append(targetTrigrams[5].W2)
               .Append(' ')
               .Append(targetTrigrams[5].W3)
               .AppendLine(".");
        }

        for (int i = 0; i < 2; i++)
            sb2.AppendLine("у нове місто.");

        string path1 = Path.Combine(_tempRoot, "corpus_part1.txt");
        string path2 = Path.Combine(_tempRoot, "corpus_part2.txt");
        File.WriteAllText(path1, sb1.ToString());
        File.WriteAllText(path2, sb2.ToString());

        return [path1, path2];
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
