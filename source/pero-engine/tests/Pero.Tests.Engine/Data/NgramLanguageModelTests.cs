using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Engine.Data.Ngrams;
using Pero.Formats.Checksums;
using Pero.Formats.Hashing;
using Pero.Formats.Ngrams;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Data;

public sealed class NgramLanguageModelTests
{
    [Fact]
    public async Task LoadAndLoadAsync_ValidModel_LooksUpBigramsAndTrigramsAccurately()
    {
        byte[] bytes = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("у", "цьому", 180)
            .AddBigram("цьому", "році", 210)
            .AddTrigram("у", "цьому", "році", 240)
            .BuildCompressedBytes();

        using var syncStream = new MemoryStream(bytes);
        NgramLanguageModel syncModel = NgramLanguageModel.Load(syncStream, LanguageCode.UkUa).AssertSuccess();

        using var asyncStream = new MemoryStream(bytes);
        NgramLanguageModel asyncModel = (await NgramLanguageModel.LoadAsync(asyncStream, LanguageCode.UkUa)).AssertSuccess();

        ulong hU = MurmurHash3.Hash("у");
        ulong hTsomu = MurmurHash3.Hash("цьому");
        ulong hRotsi = MurmurHash3.Hash("році");

        foreach (var model in new[] { syncModel, asyncModel })
        {
            model.IsEmpty.Should().BeFalse();
            model.Metadata.BigramCount.Should().Be(2);
            model.Metadata.TrigramCount.Should().Be(1);
            model.Metadata.FormatVersion.Should().Be(2);

            model.GetBigramScore(hU, hTsomu).Should().Be(180);
            model.GetBigramScore(hTsomu, hRotsi).Should().Be(210);
            model.GetTrigramScore(hU, hTsomu, hRotsi).Should().Be(240);
            model.GetBigramScore(hRotsi, hU).Should().Be(0);
        }
    }

    [Fact]
    public void EmptyModel_AlwaysReturnsZeroScores()
    {
        var empty = NgramLanguageModel.Empty(LanguageCode.UkUa);
        empty.IsEmpty.Should().BeTrue();
        empty.GetBigramScore(1UL, 2UL).Should().Be(0);
        empty.GetTrigramScore(1UL, 2UL, 3UL).Should().Be(0);
    }

    [Fact]
    public void Load_CorruptedNgramModels_ReturnExpectedFormatErrors()
    {
        byte[] valid = new SyntheticNgramStreamBuilder(LanguageCode.UkUa)
            .AddBigram("а", "б", 100)
            .AddTrigram("а", "б", "в", 150)
            .BuildCompressedBytes();

        using (var langStream = new MemoryStream(valid))
            NgramLanguageModel.Load(langStream, LanguageCode.EnUs).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        using (MemoryStream badVer = BinaryFaultInjector.MutateCompressedPayload(valid, static b =>
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4, 2), 1)))
            NgramLanguageModel.Load(badVer).AssertFailure(ErrorType.Format, "Format.UnsupportedVersion");

        using (MemoryStream badCrc = BinaryFaultInjector.MutateCompressedPayload(valid, static b => b[^1] ^= 0x55))
            NgramLanguageModel.Load(badCrc).AssertFailure(ErrorType.Format, "Format.ChecksumMismatch");

        using (MemoryStream nonMonoBuckets = MutatePayloadWithValidCrc(valid, static payload =>
        {
            // Force bucket[0] = 1 (must be 0)
            BinaryPrimitives.WriteInt32LittleEndian(payload.Slice(0, 4), 1);
        }))
            NgramLanguageModel.Load(nonMonoBuckets).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        using (MemoryStream badDecreasingBucket = MutatePayloadWithValidCrc(valid, static payload =>
        {
            // Set bucket[10] = 5 then bucket[11] = 2 (non-monotonic)
            BinaryPrimitives.WriteInt32LittleEndian(payload.Slice(10 * 4, 4), 5);
            BinaryPrimitives.WriteInt32LittleEndian(payload.Slice(11 * 4, 4), 2);
        }))
            NgramLanguageModel.Load(badDecreasingBucket).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");
    }

    [Fact]
    public async Task LoadAsync_CancelledToken_ReturnsAnalysisCancelled()
    {
        byte[] valid = new SyntheticNgramStreamBuilder(LanguageCode.UkUa).AddBigram("а", "б", 50).BuildCompressedBytes();
        using var stream = new MemoryStream(valid);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Result<NgramLanguageModel> res = await NgramLanguageModel.LoadAsync(stream, LanguageCode.UkUa, cts.Token);
        res.AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    private static MemoryStream MutatePayloadWithValidCrc(byte[] validCompressed, Action<Span<byte>> mutatePayload)
    {
        byte[] decompressed = BinaryFaultInjector.DecompressAll(validCompressed);
        Span<byte> header = decompressed.AsSpan(0, NgramFormatConstants.HeaderSizeBytes);
        Span<byte> payload = decompressed.AsSpan(NgramFormatConstants.HeaderSizeBytes);

        mutatePayload(payload);

        uint updatedCrc = Crc32.Compute(payload);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(30, 4), updatedCrc);
        return BinaryFaultInjector.CompressBytes(decompressed);
    }
}
