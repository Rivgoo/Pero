using System.Buffers;
using System.Globalization;
using System.Text;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Normalization;

/// <summary>
/// Performs NFC normalization, safe control/invisible character stripping, and exotic space standardization
/// while constructing a lossless <see cref="SourceMap"/> back to raw UTF-16 character offsets.
/// Safely handles unpaired UTF-16 surrogates without throwing from ICU normalization routines.
/// </summary>
public sealed class StandardTextNormalizer : ITextNormalizer
{
    private static readonly SearchValues<char> _dirtyChars = SearchValues.Create(
        "\u0000\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u0008\u000B\u000C\u000E\u000F" +
        "\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001A\u001B\u001C\u001D\u001E\u001F" +
        "\u007F\u00A0\u00AD\u2002\u2003\u2009\u200B\u200E\u200F\u2028\u2029\u202F\u2060\uFEFF");

    public NormalizedTextResult Normalize(SourceText sourceText)
    {
        ArgumentNullException.ThrowIfNull(sourceText);

        if (sourceText.IsEmpty)
            return new NormalizedTextResult(string.Empty, SourceMap.Identity(0));

        string raw = sourceText.Value;
        bool hasUnpairedSurrogate = ContainsUnpairedSurrogate(raw.AsSpan());
        bool isNfc = !hasUnpairedSurrogate && raw.IsNormalized(NormalizationForm.FormC);
        int firstDirty = raw.AsSpan().IndexOfAny(_dirtyChars);

        if (isNfc && firstDirty < 0)
            return new NormalizedTextResult(raw, SourceMap.Identity(raw.Length));

        return isNfc
            ? CleanNfcText(raw)
            : CleanAndComposeText(raw);
    }

    private static bool ContainsUnpairedSurrogate(ReadOnlySpan<char> span)
    {
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (!char.IsSurrogate(c))
                continue;

            if (char.IsHighSurrogate(c) && i + 1 < span.Length && char.IsLowSurrogate(span[i + 1]))
            {
                i++;
                continue;
            }

            return true;
        }

        return false;
    }

    private static NormalizedTextResult CleanNfcText(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        var anchors = new List<OffsetAnchor>();
        bool modified = false;
        int index = 0;

        while (index < raw.Length)
        {
            char c = raw[index];
            if (IsDeletedCharacter(c))
            {
                int delStart = index;
                int normPos = sb.Length;
                while (index < raw.Length && IsDeletedCharacter(raw[index]))
                    index++;

                anchors.Add(new OffsetAnchor(normPos, delStart, 0, index - delStart));
                modified = true;
                continue;
            }

            char mapped = MapCharacter(c, out bool wasMapped);
            if (wasMapped)
                modified = true;

            sb.Append(mapped);
            index++;
        }

        if (!modified)
            return new NormalizedTextResult(raw, SourceMap.Identity(raw.Length));

        string normalized = sb.ToString();
        var sourceMap = anchors.Count == 0
            ? SourceMap.Identity(normalized.Length)
            : SourceMap.FromAnchors(raw.Length, normalized.Length, anchors);

        return new NormalizedTextResult(normalized, sourceMap);
    }

    private static NormalizedTextResult CleanAndComposeText(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        var anchors = new List<OffsetAnchor>();
        int index = 0;

        while (index < raw.Length)
        {
            if (IsDeletedCharacter(raw[index]))
            {
                int delStart = index;
                int normPos = sb.Length;
                while (index < raw.Length && IsDeletedCharacter(raw[index]))
                    index++;

                anchors.Add(new OffsetAnchor(normPos, delStart, 0, index - delStart));
                continue;
            }

            if (!Rune.TryGetRuneAt(raw, index, out Rune baseRune))
            {
                sb.Append(raw[index]);
                index++;
                continue;
            }

            int clusterStart = index;
            index += baseRune.Utf16SequenceLength;

            while (index < raw.Length && Rune.TryGetRuneAt(raw, index, out Rune nextRune) && IsClusterContinuation(baseRune, nextRune))
                index += nextRune.Utf16SequenceLength;

            int rawClusterLength = index - clusterStart;
            if (rawClusterLength == baseRune.Utf16SequenceLength)
            {
                if (baseRune.IsBmp)
                    sb.Append(MapCharacter((char)baseRune.Value, out _));
                else
                    sb.Append(raw, clusterStart, rawClusterLength);

                continue;
            }

            string rawCluster = raw.Substring(clusterStart, rawClusterLength);
            string composedCluster = rawCluster.Normalize(NormalizationForm.FormC);

            int normStart = sb.Length;
            for (int k = 0; k < composedCluster.Length; k++)
                sb.Append(MapCharacter(composedCluster[k], out _));

            if (composedCluster.Length != rawClusterLength)
                anchors.Add(new OffsetAnchor(normStart, clusterStart, composedCluster.Length, rawClusterLength));
        }

        string normalized = sb.ToString();
        var sourceMap = anchors.Count == 0
            ? SourceMap.Identity(normalized.Length)
            : SourceMap.FromAnchors(raw.Length, normalized.Length, anchors);

        return new NormalizedTextResult(normalized, sourceMap);
    }

    private static bool IsClusterContinuation(Rune baseRune, Rune candidate)
    {
        var category = Rune.GetUnicodeCategory(candidate);
        if (category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark)
            return true;

        return baseRune.Value is >= 0x1100 and <= 0x115F && candidate.Value is >= 0x1160 and <= 0x11FF;
    }

    private static bool IsDeletedCharacter(char c)
    {
        if (c < 0x20)
            return c is not ('\t' or '\n' or '\r');

        return c is '\u007F' or '\u00AD' or '\u200B' or '\u200E' or '\u200F' or '\u2060' or '\uFEFF';
    }

    private static char MapCharacter(char c, out bool mapped)
    {
        switch (c)
        {
            case '\u00A0':
            case '\u2002':
            case '\u2003':
            case '\u2009':
            case '\u202F':
                mapped = true;
                return ' ';

            case '\u2028':
            case '\u2029':
                mapped = true;
                return '\n';

            default:
                mapped = false;
                return c;
        }
    }
}
