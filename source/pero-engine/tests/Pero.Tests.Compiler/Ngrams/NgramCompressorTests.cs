using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Identity;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Hashing;
using Pero.Formats.Ngrams;
using Pero.Testing.Shared.Assertions;
using Pero.Tests.Compiler.Fakes;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Ngrams;

public sealed class NgramCompressorTests : IDisposable
{
    private readonly string _tempRoot = Path.Combine(Path.GetTempPath(), "pero-tests", Guid.NewGuid().ToString("N"));
    private readonly NgramCompressor _compressor = new();

    public NgramCompressorTests() => Directory.CreateDirectory(_tempRoot);

    [Fact]
    public void MergeToArtifact_EmptyChunkList_ProducesEmptyBucketsAndZeroEntryFiles()
    {
        NgramReducedArtifact artifact = _compressor.MergeToArtifact(
            [],
            _tempRoot,
            "empty",
            minFrequency: 5).AssertSuccess();

        artifact.EntryCount.Should().Be(0);
        artifact.MaxObservedCount.Should().Be(0u);
        artifact.Buckets.Should().HaveCount(NgramFormatConstants.BucketCount);
        artifact.Buckets.Should().AllSatisfy(static offset => offset.Should().Be(0));
        new FileInfo(artifact.HashesTempPath).Length.Should().Be(0L);
        new FileInfo(artifact.CountsTempPath).Length.Should().Be(0L);
    }

    [Fact]
    public void MergeToArtifact_TenChunksWithMaxOpenStreamsFour_PerformsHierarchicalMergeAndCleansIntermediates()
    {
        ulong hashA = NgramHasher.HashBigram("альфа".AsSpan(), "бета".AsSpan());
        ulong hashB = NgramHasher.HashBigram("слово".AsSpan(), "діло".AsSpan());
        ulong hashFiltered = NgramHasher.HashBigram("мало".AsSpan(), "часто".AsSpan());

        var chunkPaths = new List<string>(10);
        for (int c = 0; c < 10; c++)
        {
            string chunkPath = Path.Combine(_tempRoot, $"chunk_{c}.tmp");
            var entries = new SortedDictionary<ulong, int>
            {
                [hashA] = c + 1,
                [hashB] = 10,
                [hashFiltered] = c < 2 ? 1 : 0
            };

            if (c >= 2)
                entries.Remove(hashFiltered);

            WriteChunkFile(chunkPath, entries);
            chunkPaths.Add(chunkPath);
        }

        var progress = new RecordingProgress<NgramMergeProgress>();
        NgramReducedArtifact artifact = _compressor.MergeToArtifact(
            chunkPaths,
            _tempRoot,
            "bi",
            minFrequency: 5,
            maxOpenStreams: 4,
            progress).AssertSuccess();

        // hashA summed = 1+2+...+10 = 55; hashB summed = 100; hashFiltered = 2 (< minFrequency 5 -> dropped)
        artifact.EntryCount.Should().Be(2);
        artifact.MaxObservedCount.Should().Be(100u);
        artifact.Buckets[0].Should().Be(0);
        artifact.Buckets[^1].Should().Be(2);
        progress.Reports.Should().NotBeEmpty();

        // Hierarchical intermediate level-1 temp files must all be deleted
        Directory.GetFiles(_tempRoot, "bi_l1_*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void WriteFinalFile_AdaptiveAndFixedQuantizationModes_ProduceExactLogarithmicByteScores()
    {
        ulong biLow = NgramHasher.HashBigram("мала".AsSpan(), "частота".AsSpan());
        ulong biHigh = NgramHasher.HashBigram("висока".AsSpan(), "частота".AsSpan());
        ulong triOnly = NgramHasher.HashTrigram("один".AsSpan(), "два".AsSpan(), "три".AsSpan());

        string biChunk = Path.Combine(_tempRoot, "bi_quant.tmp");
        string triChunk = Path.Combine(_tempRoot, "tri_quant.tmp");
        WriteChunkFile(biChunk, new SortedDictionary<ulong, int> { [biLow] = 10, [biHigh] = 500 });
        WriteChunkFile(triChunk, new SortedDictionary<ulong, int> { [triOnly] = 50 });

        NgramReducedArtifact biArtifact = _compressor.MergeToArtifact([biChunk], _tempRoot, "bi", minFrequency: 1).AssertSuccess();
        NgramReducedArtifact triArtifact = _compressor.MergeToArtifact([triChunk], _tempRoot, "tri", minFrequency: 1).AssertSuccess();

        // 1. Adaptive mode with floor (ln(501) ~ 6.21 < minAdaptiveMaxLog 10.0 -> denominator = 10.0)
        string adaptivePath = Path.Combine(_tempRoot, "adaptive.perongram");
        var writeProgress = new RecordingProgress<(long BytesProcessed, long TotalBytes)>();

        NgramFinalWriteResult adaptiveResult = _compressor.WriteFinalFile(
            new NgramFinalWriteRequest(
                adaptivePath,
                LanguageCode.UkUa,
                biArtifact,
                triArtifact,
                _tempRoot,
                NgramQuantizationMode.AdaptiveCorpusMax,
                MinAdaptiveMaxLog: 10.0d),
            writeProgress).AssertSuccess();

        adaptiveResult.EffectiveBigramMaxLog.Should().Be(10.0d);
        adaptiveResult.EffectiveTrigramMaxLog.Should().Be(10.0d);
        writeProgress.Reports.Should().NotBeEmpty();

        using (FileStream fs = File.OpenRead(adaptivePath))
        {
            NgramLanguageModel model = NgramLanguageModel.Load(fs, LanguageCode.UkUa).AssertSuccess();
            byte actualLow = model.GetBigramScore(MurmurHash3.Hash("мала"), MurmurHash3.Hash("частота"));
            byte actualHigh = model.GetBigramScore(MurmurHash3.Hash("висока"), MurmurHash3.Hash("частота"));
            byte actualTri = model.GetTrigramScore(MurmurHash3.Hash("один"), MurmurHash3.Hash("два"), MurmurHash3.Hash("три"));

            actualLow.Should().Be(ComputeExpectedByteScore(10u, 10.0d));
            actualHigh.Should().Be(ComputeExpectedByteScore(500u, 10.0d));
            actualTri.Should().Be(ComputeExpectedByteScore(50u, 10.0d));
            actualHigh.Should().BeGreaterThan(actualLow);
        }

        // 2. FixedAssumedMaxLog mode
        string fixedPath = Path.Combine(_tempRoot, "fixed.perongram");
        NgramFinalWriteResult fixedResult = _compressor.WriteFinalFile(
            new NgramFinalWriteRequest(
                fixedPath,
                LanguageCode.UkUa,
                biArtifact,
                triArtifact,
                _tempRoot,
                NgramQuantizationMode.FixedAssumedMaxLog,
                AssumedMaxLog: 16.11d)).AssertSuccess();

        fixedResult.EffectiveBigramMaxLog.Should().Be(16.11d);
        fixedResult.EffectiveTrigramMaxLog.Should().Be(16.11d);

        using (FileStream fs = File.OpenRead(fixedPath))
        {
            NgramLanguageModel fixedModel = NgramLanguageModel.Load(fs, LanguageCode.UkUa).AssertSuccess();
            byte score = fixedModel.GetBigramScore(MurmurHash3.Hash("висока"), MurmurHash3.Hash("частота"));
            score.Should().Be(ComputeExpectedByteScore(500u, 16.11d));
        }

        Directory.GetFiles(_tempRoot, "ngram_payload_*.tmp").Should().BeEmpty();
    }

    [Fact]
    public void MergeAndWrite_HandlesCancellationAndMissingDirectoryErrors()
    {
        string validChunk = Path.Combine(_tempRoot, "one.tmp");
        WriteChunkFile(validChunk, new SortedDictionary<ulong, int> { [123UL] = 10 });

        string nonexistentDir = Path.Combine(_tempRoot, "does_not_exist");
        _compressor.MergeToArtifact([validChunk], nonexistentDir, "bi", minFrequency: 1)
            .AssertFailure(ErrorType.ResourceUnavailable, "Compiler.IoFailure");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        _compressor.MergeToArtifact([validChunk], _tempRoot, "bi", minFrequency: 1, cancellationToken: cts.Token)
            .AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    private static byte ComputeExpectedByteScore(uint rawCount, double maxLog)
    {
        double logVal = Math.Log(rawCount + 1d);
        double scaled = Math.Clamp((logVal / maxLog) * 255d, 1d, 255d);
        return (byte)Math.Round(scaled);
    }

    private static void WriteChunkFile(string path, SortedDictionary<ulong, int> sortedEntries)
    {
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        Span<byte> buf = stackalloc byte[12];
        foreach ((ulong hash, int count) in sortedEntries)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(buf[..8], hash);
            BinaryPrimitives.WriteInt32LittleEndian(buf.Slice(8, 4), count);
            fs.Write(buf);
        }
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);
    }
}
