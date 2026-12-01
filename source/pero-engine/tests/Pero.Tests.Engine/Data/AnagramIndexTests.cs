using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Anagrams;
using Pero.Formats.Anagrams;
using Pero.Formats.Checksums;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Data;

public sealed class AnagramIndexTests
{
    [Fact]
    public async Task LoadAndLoadAsync_ValidIndex_RecoversExactMultisetMatchesAndRejectsCorruptStreams()
    {
        byte[] valid = new SyntheticAnagramStreamBuilder(LanguageCode.UkUa)
            .AddWords("систематизувати", "місто", "мості", "привіт", "книга")
            .BuildCompressedBytes();

        using var syncStream = new MemoryStream(valid);
        AnagramIndex syncIndex = AnagramIndex.Load(syncStream, LanguageCode.UkUa).AssertSuccess();

        using var asyncStream = new MemoryStream(valid);
        AnagramIndex asyncIndex = (await AnagramIndex.LoadAsync(asyncStream, LanguageCode.UkUa)).AssertSuccess();

        foreach (AnagramIndex index in new[] { syncIndex, asyncIndex })
        {
            index.IsEmpty.Should().BeFalse();
            index.Metadata.EntryCount.Should().Be(5);

            var hits = new List<string>();
            index.LookupByWord("сисетматизувати".AsSpan(), hits);
            hits.Should().ContainSingle().Which.Should().Be("систематизувати");

            hits.Clear();
            index.LookupByWord("отсім".AsSpan(), hits);
            hits.Should().BeEquivalentTo("місто", "мості");

            hits.Clear();
            index.LookupByWord("невідоме".AsSpan(), hits);
            hits.Should().BeEmpty();
        }

        // Empty singleton
        AnagramIndex empty = AnagramIndex.Empty(LanguageCode.UkUa);
        empty.IsEmpty.Should().BeTrue();
        var emptyHits = new List<string>();
        empty.LookupByWord("привіт".AsSpan(), emptyHits);
        emptyHits.Should().BeEmpty();

        // Language mismatch
        using (var langStream = new MemoryStream(valid))
            AnagramIndex.Load(langStream, LanguageCode.EnUs).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // Unsupported version
        using (MemoryStream badVer = BinaryFaultInjector.MutateCompressedPayload(valid, static b =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4, 2), 9)))
            AnagramIndex.Load(badVer).AssertFailure(ErrorType.Format, "Format.UnsupportedVersion");

        // CRC-32 mismatch
        using (MemoryStream badCrc = BinaryFaultInjector.MutateCompressedPayload(valid, static b => b[^1] ^= 0xFF))
            AnagramIndex.Load(badCrc).AssertFailure(ErrorType.Format, "Format.ChecksumMismatch");

        // Non-monotonic bucket with recomputed CRC
        using (MemoryStream badBuckets = MutatePayloadWithValidCrc(valid, static payload =>
            BinaryPrimitives.WriteInt32LittleEndian(payload.Slice(0, 4), 2)))
            AnagramIndex.Load(badBuckets).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // Cancellation
        using var cancelStream = new MemoryStream(valid);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Result<AnagramIndex> cancelled = await AnagramIndex.LoadAsync(cancelStream, LanguageCode.UkUa, cts.Token);
        cancelled.AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    private static MemoryStream MutatePayloadWithValidCrc(byte[] validCompressed, Action<Span<byte>> mutatePayload)
    {
        byte[] decompressed = BinaryFaultInjector.DecompressAll(validCompressed);
        Span<byte> header = decompressed.AsSpan(0, AnagramFormatConstants.HeaderSizeBytes);
        Span<byte> payload = decompressed.AsSpan(AnagramFormatConstants.HeaderSizeBytes);

        mutatePayload(payload);

        uint updatedCrc = Crc32.Compute(payload);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(26, 4), updatedCrc);
        return BinaryFaultInjector.CompressBytes(decompressed);
    }
}
