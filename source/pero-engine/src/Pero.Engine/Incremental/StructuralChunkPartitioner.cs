using System.Buffers;
using System.Globalization;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.PreTokenization.Detectors;
using Pero.Engine.Structure;

namespace Pero.Engine.Incremental;

internal readonly record struct StructuralChunkDescriptor(
    int RawStart,
    int RawLength,
    bool PrevEndedAtHardBreak,
    bool NextStartsWithListMarker,
    ulong ContentHash64)
{
    public int RawEnd => RawStart + RawLength;
}

/// <summary>
/// Partitions raw UTF-16 text into shift-invariant paragraph chunks matching <see cref="HierarchicalDocumentBuilder"/>
/// hard-break rules while protecting multi-line <see cref="SafeCodeBlockDetector"/> blocks from internal splits.
/// </summary>
internal static class StructuralChunkPartitioner
{
    private static readonly SearchValues<char> _newLineChars = SearchValues.Create("\r\n\u2028\u2029");

    private static readonly HashSet<string> _fallbackTerminators =
        new(StringComparer.Ordinal) { ".", "!", "?", "…", "..", "...", "....", "?!", "!?", "!!", "!!!", "??", "???" };

    private static readonly HashSet<string> _fallbackClosing =
        new(StringComparer.Ordinal) { "»", "\"", "“", "”", "’", "'", ")", "]", "}", ">" };

    public static List<StructuralChunkDescriptor> Partition(
        string rawText,
        StructuralBreakOptions? options,
        IPreTokenizer? preTokenizer,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rawText);

        if (rawText.Length == 0)
            return [];

        IReadOnlySet<string> terminators = options?.Terminators ?? _fallbackTerminators;
        IReadOnlySet<string> closingPunct = options?.ClosingPunctuation ?? _fallbackClosing;
        bool breakOnBlankLine = options?.BreakParagraphOnBlankLine ?? true;
        bool breakAfterColonOrTerm = options?.BreakParagraphAfterColonOrTerminatorNewLine ?? true;
        bool breakBeforeList = options?.BreakParagraphBeforeListMarker ?? true;

        if (!rawText.AsSpan().ContainsAny(_newLineChars))
        {
            return
            [
                new StructuralChunkDescriptor(
                    0,
                    rawText.Length,
                    PrevEndedAtHardBreak: true,
                    NextStartsWithListMarker: false,
                    Fnv1aHash.Compute64(rawText.AsSpan()))
            ];
        }

        List<TextSpan>? protectedSpans = CollectMultiLineProtectedSpans(rawText, preTokenizer, cancellationToken);
        var chunks = new List<StructuralChunkDescriptor>(16);

        int chunkStart = 0;
        int i = 0;

        while (i < rawText.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int nlOffset = rawText.AsSpan(i).IndexOfAny(_newLineChars);
            if (nlOffset < 0)
                break;

            int nlStart = i + nlOffset;
            int nlEnd = (rawText[nlStart] == '\r' && nlStart + 1 < rawText.Length && rawText[nlStart + 1] == '\n')
                ? nlStart + 2
                : nlStart + 1;

            i = nlEnd;

            if (!IsSafeClusterSplitBoundary(rawText, nlEnd))
                continue;

            if (IsInsideProtectedSpan(nlStart, protectedSpans))
                continue;

            bool hasSignificantBefore = HasSignificantTokensInSlice(rawText, chunkStart, nlStart, protectedSpans);
            bool breaksViaExclOrQuest = IsPrecededByExclamationOrQuestion(rawText, chunkStart, nlStart, closingPunct);
            if (!hasSignificantBefore && !breaksViaExclOrQuest)
                continue;

            if (!HasNonStrippedContent(rawText.AsSpan(nlEnd)))
                continue;

            bool isBlankBreak = breakOnBlankLine && IsFollowedByBlankLine(rawText, nlEnd);
            bool isColonOrTermBreak = breakAfterColonOrTerm && IsPrecededByColonOrTerminator(rawText, chunkStart, nlStart, terminators, closingPunct);
            bool nextIsList = breakBeforeList && StartsWithListMarker(rawText, nlEnd);

            if (!isBlankBreak && !isColonOrTermBreak && !nextIsList)
                continue;

            ReadOnlySpan<char> slice = rawText.AsSpan(chunkStart, nlEnd - chunkStart);
            chunks.Add(new StructuralChunkDescriptor(
                chunkStart,
                nlEnd - chunkStart,
                PrevEndedAtHardBreak: true,
                NextStartsWithListMarker: nextIsList,
                Fnv1aHash.Compute64(slice)));

            chunkStart = nlEnd;
        }

        if (chunkStart < rawText.Length)
        {
            ReadOnlySpan<char> tailSlice = rawText.AsSpan(chunkStart);
            chunks.Add(new StructuralChunkDescriptor(
                chunkStart,
                rawText.Length - chunkStart,
                PrevEndedAtHardBreak: true,
                NextStartsWithListMarker: false,
                Fnv1aHash.Compute64(tailSlice)));
        }

        return chunks;
    }

    private static List<TextSpan>? CollectMultiLineProtectedSpans(
        string rawText,
        IPreTokenizer? preTokenizer,
        CancellationToken cancellationToken)
    {
        if (!MayContainMultiLineCodeBlock(rawText.AsSpan()))
            return null;

        List<TextSpan>? spans = null;
        if (preTokenizer is not null)
        {
            IReadOnlyList<TextFragment> fragments = preTokenizer.Scan(rawText, cancellationToken);
            for (int i = 0; i < fragments.Count; i++)
            {
                TextFragment frag = fragments[i];
                if (frag.Kind == FragmentKind.ProtectedEntity && frag.Text.AsSpan().ContainsAny(_newLineChars))
                {
                    spans ??= [];
                    spans.Add(frag.Span);
                }
            }

            return spans;
        }

        var fallbackCode = new SafeCodeBlockDetector();
        var temp = new List<TextFragment>();
        fallbackCode.Detect(rawText.AsSpan(), temp, cancellationToken);
        for (int i = 0; i < temp.Count; i++)
        {
            if (temp[i].Text.AsSpan().ContainsAny(_newLineChars))
            {
                spans ??= [];
                spans.Add(temp[i].Span);
            }
        }

        return spans;
    }

    private static bool MayContainMultiLineCodeBlock(ReadOnlySpan<char> text) =>
        (text.Contains('{') && text.Contains('}')) ||
        (text.Contains('<') && (text.Contains("</", StringComparison.Ordinal) || text.Contains("/>", StringComparison.Ordinal))) ||
        (text.Contains(';') &&
         (text.Contains("SELECT", StringComparison.Ordinal) ||
          text.Contains("INSERT", StringComparison.Ordinal) ||
          text.Contains("UPDATE", StringComparison.Ordinal) ||
          text.Contains("DELETE", StringComparison.Ordinal) ||
          text.Contains("DROP", StringComparison.Ordinal))) ||
        (text.Contains('|') && text.Contains("do", StringComparison.Ordinal)) ||
        text.Contains("def ", StringComparison.Ordinal) ||
        text.Contains(":\n", StringComparison.Ordinal) ||
        text.Contains(":\r\n", StringComparison.Ordinal);

    private static bool IsInsideProtectedSpan(int pos, List<TextSpan>? spans)
    {
        if (spans is null || spans.Count == 0)
            return false;

        int lo = 0;
        int hi = spans.Count - 1;
        while (lo <= hi)
        {
            int mid = lo + ((hi - lo) >> 1);
            TextSpan s = spans[mid];
            if (pos < s.Start)
                hi = mid - 1;
            else if (pos >= s.End)
                lo = mid + 1;
            else
                return true;
        }

        return false;
    }

    private static bool IsSafeClusterSplitBoundary(string text, int index)
    {
        if (index <= 0 || index >= text.Length)
            return true;

        char prev = text[index - 1];
        char next = text[index];
        if (char.IsHighSurrogate(prev) && char.IsLowSurrogate(next))
            return false;

        UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(next);
        return cat is not UnicodeCategory.NonSpacingMark and
               not UnicodeCategory.SpacingCombiningMark and
               not UnicodeCategory.EnclosingMark;
    }

    private static bool IsFollowedByBlankLine(string text, int start)
    {
        int i = start;
        while (i < text.Length && IsHorizontalOrStrippedChar(text[i]))
            i++;

        return i < text.Length && IsNewLineChar(text[i]);
    }

    private static bool IsPrecededByColonOrTerminator(
        string text,
        int minBound,
        int nlStart,
        IReadOnlySet<string> terminators,
        IReadOnlySet<string> closingPunct)
    {
        int i = nlStart - 1;
        while (i >= minBound && IsHorizontalOrStrippedChar(text[i]))
            i--;

        while (i >= minBound)
        {
            if (closingPunct.Contains(text[i].ToString()))
            {
                i--;
                continue;
            }

            if (text[i] == ':')
                return true;

            if (text[i] == '…')
                return terminators.Contains("…");

            if (text[i] == '.')
            {
                int runEnd = i + 1;
                while (i >= minBound && text[i] == '.')
                    i--;

                string run = text.Substring(i + 1, runEnd - (i + 1));
                return terminators.Contains(run);
            }

            if (text[i] is '!' or '?')
            {
                int runEnd = i + 1;
                while (i >= minBound && text[i] is '!' or '?')
                    i--;

                string run = text.Substring(i + 1, runEnd - (i + 1));
                return terminators.Contains(run);
            }

            return false;
        }

        return false;
    }

    private static bool IsPrecededByExclamationOrQuestion(
        string text,
        int minBound,
        int nlStart,
        IReadOnlySet<string> closingPunct)
    {
        int i = nlStart - 1;
        while (i >= minBound && IsHorizontalOrStrippedChar(text[i]))
            i--;

        while (i >= minBound && closingPunct.Contains(text[i].ToString()))
            i--;

        return i >= minBound && text[i] is '!' or '?';
    }

    private static bool StartsWithListMarker(string text, int start)
    {
        int i = start;
        while (i < text.Length && IsHorizontalOrStrippedChar(text[i]))
            i++;

        if (i >= text.Length)
            return false;

        char first = text[i];
        if (first is '-' or '•' or '*' or '—')
            return i + 1 < text.Length && IsHorizontalOrStrippedChar(text[i + 1]);

        if (char.IsDigit(first))
        {
            while (i < text.Length && char.IsDigit(text[i]))
                i++;

            return i < text.Length && text[i] is '.' or ')';
        }

        if (char.IsLetter(first) && i + 1 < text.Length)
            return text[i + 1] is ')';

        return false;
    }

    private static bool HasSignificantTokensInSlice(
        string text,
        int startInclusive,
        int endExclusive,
        List<TextSpan>? protectedSpans)
    {
        if (protectedSpans is not null)
        {
            for (int s = 0; s < protectedSpans.Count; s++)
            {
                TextSpan span = protectedSpans[s];
                if (span.Start < endExclusive && span.End > startInclusive)
                    return true;
            }
        }

        for (int i = startInclusive; i < endExclusive; i++)
        {
            if (char.IsLetterOrDigit(text[i]))
                return true;
        }

        return false;
    }

    private static bool HasNonStrippedContent(ReadOnlySpan<char> span)
    {
        for (int i = 0; i < span.Length; i++)
        {
            char c = span[i];
            if (!IsHorizontalOrStrippedChar(c) && !IsNewLineChar(c))
                return true;
        }

        return false;
    }

    private static bool IsNewLineChar(char c) =>
        c is '\r' or '\n' or '\u2028' or '\u2029';

    private static bool IsHorizontalOrStrippedChar(char c)
    {
        if (c is ' ' or '\t' or '\u00A0' or '\u2002' or '\u2003' or '\u2009' or '\u202F' or
            '\u007F' or '\u00AD' or '\u200B' or '\u200E' or '\u200F' or '\u2060' or '\uFEFF')
        {
            return true;
        }

        return c < 0x20 && c is not ('\t' or '\n' or '\r');
    }
}
