using System.Buffers.Binary;
using Pero.Formats.Encoding;
using Pero.Formats.Headers;

namespace Pero.Formats.Anagrams;

/// <summary>
/// Format v1 header for compressed <c>.peroanagram</c> multiset-signature anagram indices.
/// </summary>
public readonly record struct AnagramBinaryHeaderV1
{
    public AnagramBinaryHeaderV1(
        string languageCode,
        int entryCount,
        uint payloadCrc32)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(languageCode);
        ArgumentOutOfRangeException.ThrowIfNegative(entryCount);

        LanguageCode = languageCode;
        EntryCount = entryCount;
        PayloadCrc32 = payloadCrc32;
    }

    public string LanguageCode { get; }
    public int EntryCount { get; }
    public uint PayloadCrc32 { get; }

    public void WriteTo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[AnagramFormatConstants.HeaderSizeBytes];
        WriteTo(buffer);
        stream.Write(buffer);
    }

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < AnagramFormatConstants.HeaderSizeBytes)
            throw new ArgumentException($"Destination buffer must be at least {AnagramFormatConstants.HeaderSizeBytes} bytes.", nameof(destination));

        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(0, 4), AnagramFormatConstants.MagicNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4, 2), AnagramFormatConstants.FormatVersion);
        FixedAsciiTagCodec.Write(destination.Slice(6, AnagramFormatConstants.LanguageTagFieldBytes), LanguageCode);
        BinaryPrimitives.WriteInt32LittleEndian(destination.Slice(22, 4), EntryCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(26, 4), PayloadCrc32);
    }

    public static HeaderParseOutcome<AnagramBinaryHeaderV1> ReadFrom(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[AnagramFormatConstants.HeaderSizeBytes];
        int bytesRead = stream.ReadAtLeast(buffer, AnagramFormatConstants.HeaderSizeBytes, throwOnEndOfStream: false);
        if (bytesRead < AnagramFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {AnagramFormatConstants.HeaderSizeBytes}-byte Anagram header, got {bytesRead} bytes.");
        }

        return ReadFrom(buffer);
    }

    public static HeaderParseOutcome<AnagramBinaryHeaderV1> ReadFrom(ReadOnlySpan<byte> source)
    {
        if (source.Length < AnagramFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {AnagramFormatConstants.HeaderSizeBytes}-byte Anagram header, got {source.Length} bytes.");
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(0, 4));
        if (magic != AnagramFormatConstants.MagicNumber)
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.InvalidMagic,
                default,
                FoundMagic: magic,
                DiagnosticMessage: $"Invalid Anagram magic number: 0x{magic:X8}.");
        }

        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(4, 2));
        if (version != AnagramFormatConstants.FormatVersion)
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.UnsupportedVersion,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: $"Unsupported Anagram format version: {version}.");
        }

        if (!FixedAsciiTagCodec.TryRead(source.Slice(6, AnagramFormatConstants.LanguageTagFieldBytes), out string languageCode))
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "Anagram header contains an empty or invalid language code.");
        }

        int entryCount = BinaryPrimitives.ReadInt32LittleEndian(source.Slice(22, 4));
        uint payloadCrc32 = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(26, 4));

        if (entryCount < 0)
        {
            return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "Anagram header contains a negative entry count.");
        }

        var header = new AnagramBinaryHeaderV1(languageCode, entryCount, payloadCrc32);

        return new HeaderParseOutcome<AnagramBinaryHeaderV1>(
            HeaderParseStatus.Success,
            header,
            FoundMagic: magic,
            FoundVersion: version);
    }
}
