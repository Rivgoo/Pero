using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Engine.Data.Fst;
using Pero.Formats.Checksums;
using Pero.Formats.Dictionary;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.Engine.Data;

public sealed class FstMorphologicalLexiconTests
{
    private readonly SyntheticMorphologyDecoder _decoder = new();

    [Fact]
    public async Task LoadAndLoadAsync_ValidSyntheticDictionary_SupportsLookupsAnalyzeAndParadigms()
    {
        byte[] validBytes = BuildRichSyntheticDictionary();

        using var syncStream = new MemoryStream(validBytes);
        FstMorphologicalLexicon<SyntheticMorphologyTag> syncLexicon =
            FstMorphologicalLexicon.Load(syncStream, _decoder, LanguageCode.UkUa).AssertSuccess();

        using var asyncStream = new MemoryStream(validBytes);
        FstMorphologicalLexicon<SyntheticMorphologyTag> asyncLexicon =
            (await FstMorphologicalLexicon.LoadAsync(asyncStream, _decoder, LanguageCode.UkUa)).AssertSuccess();

        foreach (var lexicon in new[] { syncLexicon, asyncLexicon })
        {
            lexicon.Metadata.Language.Should().Be(LanguageCode.UkUa);
            lexicon.Metadata.FormatVersion.Should().Be(2);
            lexicon.Metadata.EntryCount.Should().Be(4u);
            lexicon.Metadata.LemmaCount.Should().Be(2u);

            lexicon.Contains("книги".AsSpan()).Should().BeTrue();
            lexicon.Contains("неіснуюче".AsSpan()).Should().BeFalse();
            lexicon.Contains(ReadOnlySpan<char>.Empty).Should().BeFalse();

            lexicon.TryGetFrequencyAndTags("книгу".AsSpan(), out byte freq, out SyntheticMorphologyTag[] tags).Should().BeTrue();
            freq.Should().Be(24);
            tags.Should().ContainSingle().Which.Features.Should().Be("v_zna:s");

            IReadOnlyList<MorphologicalEntry> homonyms = lexicon.Analyze("книги");
            homonyms.Should().HaveCount(2);
            homonyms.Should().AllSatisfy(static e => e.Lemma.Should().Be("книга"));

            IReadOnlyList<WordForm<SyntheticMorphologyTag>> paradigm = lexicon.GetAllForms("книга");
            paradigm.Select(static f => f.Form).Should().Contain(["книга", "книги", "книгу"]);
            lexicon.GetAllForms("невідома").Should().BeEmpty();
        }
    }

    [Fact]
    public void Load_CorruptedStreamsAndFaultInjectedBinaries_ReturnCleanFormatErrors()
    {
        byte[] validBytes = BuildRichSyntheticDictionary();

        // 1. Corrupt deflate stream
        using (var garbage = new MemoryStream([0x01, 0x02, 0x03, 0x04]))
            FstMorphologicalLexicon.Load(garbage, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 2. Truncated header
        using (MemoryStream truncated = BinaryFaultInjector.TruncateCompressedPayload(validBytes, 20))
            FstMorphologicalLexicon.Load(truncated, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 3. Invalid magic
        using (MemoryStream badMagic = BinaryFaultInjector.MutateCompressedPayload(validBytes, static buf =>
            BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(0, 4), 0xBAD00001u)))
            FstMorphologicalLexicon.Load(badMagic, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 4. Unsupported version (v1)
        using (MemoryStream badVersion = BinaryFaultInjector.MutateCompressedPayload(validBytes, static buf =>
            BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(4, 2), 1)))
            FstMorphologicalLexicon.Load(badVersion, _decoder).AssertFailure(ErrorType.Format, "Format.UnsupportedVersion");

        // 5. Language mismatch
        using (var langStream = new MemoryStream(validBytes))
            FstMorphologicalLexicon.Load(langStream, _decoder, LanguageCode.EnUs).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 6. CRC-32 mismatch (payload mutated without updating header CRC)
        using (MemoryStream badCrc = BinaryFaultInjector.MutateCompressedPayload(validBytes, static buf => buf[^1] ^= 0xFF))
            FstMorphologicalLexicon.Load(badCrc, _decoder).AssertFailure(ErrorType.Format, "Format.ChecksumMismatch");

        // 7. Out-of-range TagId in forward rule (with CRC recomputed so structural check catches it)
        using (MemoryStream badRuleTag = MutatePayloadWithValidCrc(validBytes, static (header, payload) =>
        {
            uint tagsSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(30, 4));
            uint suffixBytesLen = BinaryPrimitives.ReadUInt32LittleEndian(payload.Slice((int)tagsSize, 4));
            int firstRuleTagOffset = (int)tagsSize + 4 + (int)suffixBytesLen + 6;
            BinaryPrimitives.WriteUInt16LittleEndian(payload.Slice(firstRuleTagOffset, 2), 9999);
        }))
            FstMorphologicalLexicon.Load(badRuleTag, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 8. Out-of-bounds forward FST arc offset (with CRC recomputed)
        using (MemoryStream badForwardArc = MutatePayloadWithValidCrc(validBytes, static (header, payload) =>
        {
            uint fstSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(46, 4));
            uint lemmaSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(50, 4));
            int fstStart = payload.Length - (int)lemmaSize - (int)fstSize;
            BinaryPrimitives.WriteUInt32LittleEndian(payload.Slice(fstStart + 4, 4), 999_999u);
        }))
            FstMorphologicalLexicon.Load(badForwardArc, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 9. Out-of-bounds lemma FST arc offset (with CRC recomputed)
        using (MemoryStream badLemmaArc = MutatePayloadWithValidCrc(validBytes, static (header, payload) =>
        {
            uint lemmaSize = BinaryPrimitives.ReadUInt32LittleEndian(header.Slice(50, 4));
            int lemmaStart = payload.Length - (int)lemmaSize;
            BinaryPrimitives.WriteUInt32LittleEndian(payload.Slice(lemmaStart + 4, 4), 999_999u);
        }))
            FstMorphologicalLexicon.Load(badLemmaArc, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");

        // 10. Truncated compressed payload after valid header
        using (MemoryStream truncatedBody = BinaryFaultInjector.TruncateCompressedPayload(validBytes, FstFormatConstants.HeaderSizeBytes + 4))
            FstMorphologicalLexicon.Load(truncatedBody, _decoder).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");
    }

    [Fact]
    public async Task LoadAsync_CancelledToken_ReturnsAnalysisCancelled()
    {
        byte[] validBytes = BuildRichSyntheticDictionary();
        using var stream = new MemoryStream(validBytes);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Result<FstMorphologicalLexicon<SyntheticMorphologyTag>> res =
            await FstMorphologicalLexicon.LoadAsync(stream, _decoder, LanguageCode.UkUa, cts.Token);

        res.AssertFailure(ErrorType.Cancelled, "Engine.AnalysisCancelled");
    }

    private static byte[] BuildRichSyntheticDictionary() =>
        new SyntheticFstStreamBuilder(LanguageCode.UkUa)
            .AddEntry("книга", "книга", new SyntheticMorphologyTag("noun", "v_naz:s"), 28)
            .AddEntry("книги", "книга", new SyntheticMorphologyTag("noun", "v_rod:s"), 22)
            .AddEntry("книги", "книга", new SyntheticMorphologyTag("noun", "v_naz:p"), 20)
            .AddEntry("книгу", "книга", new SyntheticMorphologyTag("noun", "v_zna:s"), 24)
            .AddEntry("читати", "читати", new SyntheticMorphologyTag("verb", "inf"), 26)
            .BuildCompressedBytes();

    private static MemoryStream MutatePayloadWithValidCrc(
        byte[] validCompressed,
        Action<Span<byte>, Span<byte>> mutate)
    {
        byte[] decompressed = BinaryFaultInjector.DecompressAll(validCompressed);
        Span<byte> header = decompressed.AsSpan(0, FstFormatConstants.HeaderSizeBytes);
        Span<byte> payload = decompressed.AsSpan(FstFormatConstants.HeaderSizeBytes);

        mutate(header, payload);

        uint updatedCrc = Crc32.Compute(payload);
        BinaryPrimitives.WriteUInt32LittleEndian(header.Slice(54, 4), updatedCrc);

        return BinaryFaultInjector.CompressBytes(decompressed);
    }
}
