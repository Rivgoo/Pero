using System.Buffers.Binary;
using Pero.Formats.Encoding;
using Pero.Formats.Headers;

namespace Pero.Formats.Dictionary;

/// <summary>
/// Format v2 header for compressed <c>.perodic</c> morphological dictionaries.
/// </summary>
public readonly record struct FstBinaryHeaderV2
{
    public FstBinaryHeaderV2(
        string languageCode,
        uint entryCount,
        uint lemmaCount,
        uint tagsBlobSize,
        uint rulesCount,
        uint reverseRulesCount,
        uint paradigmsCount,
        uint fstSize,
        uint lemmaFstSize,
        uint payloadCrc32)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(languageCode);

        LanguageCode = languageCode;
        EntryCount = entryCount;
        LemmaCount = lemmaCount;
        TagsBlobSize = tagsBlobSize;
        RulesCount = rulesCount;
        ReverseRulesCount = reverseRulesCount;
        ParadigmsCount = paradigmsCount;
        FstSize = fstSize;
        LemmaFstSize = lemmaFstSize;
        PayloadCrc32 = payloadCrc32;
    }

    public string LanguageCode { get; }
    public uint EntryCount { get; }
    public uint LemmaCount { get; }
    public uint TagsBlobSize { get; }
    public uint RulesCount { get; }
    public uint ReverseRulesCount { get; }
    public uint ParadigmsCount { get; }
    public uint FstSize { get; }
    public uint LemmaFstSize { get; }
    public uint PayloadCrc32 { get; }

    public void WriteTo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[FstFormatConstants.HeaderSizeBytes];
        WriteTo(buffer);
        stream.Write(buffer);
    }

    public void WriteTo(Span<byte> destination)
    {
        if (destination.Length < FstFormatConstants.HeaderSizeBytes)
            throw new ArgumentException($"Destination buffer must be at least {FstFormatConstants.HeaderSizeBytes} bytes.", nameof(destination));

        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(0, 4), FstFormatConstants.MagicNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(destination.Slice(4, 2), FstFormatConstants.FormatVersion);
        FixedAsciiTagCodec.Write(destination.Slice(6, FstFormatConstants.LanguageTagFieldBytes), LanguageCode);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(22, 4), EntryCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(26, 4), LemmaCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(30, 4), TagsBlobSize);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(34, 4), RulesCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(38, 4), ReverseRulesCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(42, 4), ParadigmsCount);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(46, 4), FstSize);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(50, 4), LemmaFstSize);
        BinaryPrimitives.WriteUInt32LittleEndian(destination.Slice(54, 4), PayloadCrc32);
    }

    public static HeaderParseOutcome<FstBinaryHeaderV2> ReadFrom(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);

        Span<byte> buffer = stackalloc byte[FstFormatConstants.HeaderSizeBytes];
        int bytesRead = stream.ReadAtLeast(buffer, FstFormatConstants.HeaderSizeBytes, throwOnEndOfStream: false);
        if (bytesRead < FstFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {FstFormatConstants.HeaderSizeBytes}-byte FST header, got {bytesRead} bytes.");
        }

        return ReadFrom(buffer);
    }

    public static HeaderParseOutcome<FstBinaryHeaderV2> ReadFrom(ReadOnlySpan<byte> source)
    {
        if (source.Length < FstFormatConstants.HeaderSizeBytes)
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.Truncated,
                default,
                DiagnosticMessage: $"Expected {FstFormatConstants.HeaderSizeBytes}-byte FST header, got {source.Length} bytes.");
        }

        uint magic = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(0, 4));
        if (magic != FstFormatConstants.MagicNumber)
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.InvalidMagic,
                default,
                FoundMagic: magic,
                DiagnosticMessage: $"Invalid FST magic number: 0x{magic:X8}.");
        }

        ushort version = BinaryPrimitives.ReadUInt16LittleEndian(source.Slice(4, 2));
        if (version != FstFormatConstants.FormatVersion)
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.UnsupportedVersion,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: $"Unsupported FST format version: {version}.");
        }

        if (!FixedAsciiTagCodec.TryRead(source.Slice(6, FstFormatConstants.LanguageTagFieldBytes), out string languageCode))
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "FST header contains an empty or invalid language code.");
        }

        uint entryCount = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(22, 4));
        uint lemmaCount = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(26, 4));
        uint tagsBlobSize = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(30, 4));
        uint rulesCount = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(34, 4));
        uint reverseRulesCount = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(38, 4));
        uint paradigmsCount = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(42, 4));
        uint fstSize = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(46, 4));
        uint lemmaFstSize = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(50, 4));
        uint payloadCrc32 = BinaryPrimitives.ReadUInt32LittleEndian(source.Slice(54, 4));

        if (rulesCount > FstFormatConstants.MaxRulesCount ||
            reverseRulesCount > FstFormatConstants.MaxReverseRulesCount ||
            paradigmsCount > FstFormatConstants.MaxParadigmsCount)
        {
            return new HeaderParseOutcome<FstBinaryHeaderV2>(
                HeaderParseStatus.InvalidMetadata,
                default,
                FoundMagic: magic,
                FoundVersion: version,
                DiagnosticMessage: "FST header rule or paradigm counts exceed format limits.");
        }

        var header = new FstBinaryHeaderV2(
            languageCode,
            entryCount,
            lemmaCount,
            tagsBlobSize,
            rulesCount,
            reverseRulesCount,
            paradigmsCount,
            fstSize,
            lemmaFstSize,
            payloadCrc32);

        return new HeaderParseOutcome<FstBinaryHeaderV2>(
            HeaderParseStatus.Success,
            header,
            FoundMagic: magic,
            FoundVersion: version);
    }
}
