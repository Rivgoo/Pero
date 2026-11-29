using System.Buffers.Binary;
using Pero.Formats.Encoding;
using Pero.Formats.Headers;

namespace Pero.Formats.Ngrams;

/// <summary>
/// Format v2 header for compressed <c>.perongram</c> bucketed N-gram models.
/// </summary>
public readonly record struct NgramBinaryHeaderV2
{
    public NgramBinaryHeaderV2(
        string languageCode,
        int bigramCount,
        int trigramCount,
        uint payloadCrc32)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(languageCode);
        ArgumentOutOfRangeException.ThrowIfNegative(bigramCount);
        ArgumentOutOfRangeException.ThrowIfNegative(trigramCount);

        LanguageCode = languageCode;
        BigramCount = bigramCount;
        TrigramCount = trigramCount;
        PayloadCrc32 = payloadCrc32;
    }

    public string LanguageCode { get; }
    public int BigramCount { get; }
    public int TrigramCount { get; }
    public uint PayloadCrc32 { get; }

    public void WriteTo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[NgramFormatConstants.HeaderSizeBytes];
        WriteTo(buffer);
        stream.Write(buffer);
    }

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < NgramFormatConstants.HeaderSizeBytes)
            throw new ArgumentException($"Destination buffer must be at least {NgramFormatConstants.HeaderSizeBytes} bytes.", nameof(destination));

        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(0, 4), NgramFormatConstants.MagicNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4, 2), NgramFormatConstants.FormatVersion);
        FixedAsciiTagCodec.Write(destination.Slice(6, NgramFormatConstants.LanguageTagFieldBytes), LanguageCode);
        BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(22, 4), BigramCount);
        BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(26, 4), TrigramCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(30, 4), PayloadCrc32);
    }

    public static HeaderParseOutcome<NgramBinaryHeaderV2> ReadFrom(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[NgramFormatConstants.HeaderSizeBytes];
        int bytesRead = stream.ReadAtLeast(buffer, NgramFormatConstants.HeaderSizeBytes, throwOnEndOfStream: false);
        if (bytesRead < NgramFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {NgramFormatConstants.HeaderSizeBytes}-byte N-gram header, got {bytesRead} bytes.");
        }

        return ReadFrom(buffer);
    }

    public static HeaderParseOutcome<NgramBinaryHeaderV2> ReadFrom(ReadOnlySpan<byte> source)
    {
        if (source.Length < NgramFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {NgramFormatConstants.HeaderSizeBytes}-byte N-gram header, got {source.Length} bytes.");
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(0, 4));
        if (magic != NgramFormatConstants.MagicNumber)
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.InvalidMagic,
                default,
                FoundMagic: magic,
                DiagnosticMessage: $"Invalid N-gram magic number: 0x{magic:X8}.");
        }

        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(4, 2));
        if (version != NgramFormatConstants.FormatVersion)
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.UnsupportedVersion,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: $"Unsupported N-gram format version: {version}.");
        }

        if (!FixedAsciiTagCodec.TryRead(source.Slice(6, NgramFormatConstants.LanguageTagFieldBytes), out string languageCode))
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "N-gram header contains an empty or invalid language code.");
        }

        int bigramCount = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(22, 4));
        int trigramCount = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(26, 4));
        uint payloadCrc32 = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(30, 4));

        if (bigramCount < 0 || trigramCount < 0)
        {
            return new HeaderParseOutcome<NgramBinaryHeaderV2>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "N-gram header contains negative bigram or trigram counts.");
        }

        var header = new NgramBinaryHeaderV2(languageCode, bigramCount, trigramCount, payloadCrc32);

        return new HeaderParseOutcome<NgramBinaryHeaderV2>(
            HeaderParseStatus.Success,
            header,
            FoundMagic: magic,
            FoundVersion: version);
    }
}
