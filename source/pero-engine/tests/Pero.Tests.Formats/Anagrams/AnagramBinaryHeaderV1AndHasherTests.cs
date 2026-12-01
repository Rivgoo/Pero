using System.Buffers.Binary;
using Pero.Formats.Anagrams;
using Pero.Formats.Headers;

namespace Pero.Tests.Formats.Anagrams;

public sealed class AnagramBinaryHeaderV1AndHasherTests
{
    [Fact]
    public void AnagramFormatConstants_MatchFormatV1Specification()
    {
        AnagramFormatConstants.MagicNumber.Should().Be(0x414E474Du);
        AnagramFormatConstants.FormatVersion.Should().Be(1);
        AnagramFormatConstants.LanguageTagFieldBytes.Should().Be(16);
        AnagramFormatConstants.BucketCount.Should().Be(65_537);
        AnagramFormatConstants.HeaderSizeBytes.Should().Be(30);
    }

    [Fact]
    public void WriteToAndReadFrom_ProducesExact30ByteLittleEndianLayoutAndHandlesCorruption()
    {
        var expected = new AnagramBinaryHeaderV1("uk-UA", 180_000, 0xCAFEBABEu);
        byte[] buffer = new byte[AnagramFormatConstants.HeaderSizeBytes];
        expected.WriteTo(buffer);

        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(0, 4)).Should().Be(AnagramFormatConstants.MagicNumber);
        BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(4, 2)).Should().Be(1);
        BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(22, 4)).Should().Be(180_000);
        BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(26, 4)).Should().Be(0xCAFEBABEu);

        HeaderParseOutcome<AnagramBinaryHeaderV1> fromSpan = AnagramBinaryHeaderV1.ReadFrom(buffer);
        fromSpan.IsSuccess.Should().BeTrue();
        fromSpan.Header.Should().Be(expected);

        using var ms = new MemoryStream();
        expected.WriteTo(ms);
        ms.Position = 0;
        HeaderParseOutcome<AnagramBinaryHeaderV1> fromStream = AnagramBinaryHeaderV1.ReadFrom(ms);
        fromStream.IsSuccess.Should().BeTrue();
        fromStream.Header.Should().Be(expected);

        // Truncated
        AnagramBinaryHeaderV1.ReadFrom(buffer.AsSpan(0, 29)).Status.Should().Be(HeaderParseStatus.Truncated);

        // Invalid magic
        byte[] badMagic = [.. buffer];
        BinaryPrimitives.WriteUInt32LittleEndian(badMagic.AsSpan(0, 4), 0x12345678u);
        AnagramBinaryHeaderV1.ReadFrom(badMagic).Status.Should().Be(HeaderParseStatus.InvalidMagic);

        // Unsupported version
        byte[] badVersion = [.. buffer];
        BinaryPrimitives.WriteUInt16LittleEndian(badVersion.AsSpan(4, 2), 2);
        AnagramBinaryHeaderV1.ReadFrom(badVersion).Status.Should().Be(HeaderParseStatus.UnsupportedVersion);

        // Negative entry count
        byte[] negativeCount = [.. buffer];
        BinaryPrimitives.WriteInt32LittleEndian(negativeCount.AsSpan(22, 4), -1);
        AnagramBinaryHeaderV1.ReadFrom(negativeCount).Status.Should().Be(HeaderParseStatus.InvalidMetadata);
    }

    [Fact]
    public void AnagramSignatureHasher_ProducesIdentical48BitFingerprintsForAllPermutations()
    {
        ulong sigOriginal = AnagramSignatureHasher.ComputeFromWord("систематизувати".AsSpan());
        ulong sigScrambled = AnagramSignatureHasher.ComputeFromWord("стисематизувати".AsSpan());
        ulong sigReversed = AnagramSignatureHasher.ComputeFromWord("итавузитаметсис".AsSpan());
        ulong sigDifferent = AnagramSignatureHasher.ComputeFromWord("систематизували".AsSpan());

        sigOriginal.Should().Be(sigScrambled);
        sigOriginal.Should().Be(sigReversed);
        sigOriginal.Should().NotBe(sigDifferent);
        (sigOriginal >> 48).Should().Be(0UL);

        (int bucket, uint suffix) = AnagramSignatureHasher.SplitFingerprint(sigOriginal);
        bucket.Should().BeInRange(0, 65_535);
        ((((ulong)bucket) << 32) | suffix).Should().Be(sigOriginal);

        AnagramSignatureHasher.ComputeFromWord(ReadOnlySpan<char>.Empty).Should().Be(0UL);
    }
}
