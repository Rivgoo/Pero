using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Engine.Lexing;

public delegate bool CompoundLookupPredicate(ReadOnlySpan<char> normalizedCandidate);

/// <summary>
/// Performs zero-allocation greedy Maximal Munch merging over adjacent tokens joined by hyphens
/// (including Unicode hyphen U+2010 and non-breaking hyphen U+2011) or slashes when the combined form
/// exists in the language lexicon or compound abbreviation profile.
/// </summary>
public sealed class LexiconCompoundResolver
{
    private const int MaxCandidateChars = 128;
    private const int MaxJoinedSegments = 3;

    public IReadOnlyList<Token> Resolve(
        string normalizedText,
        IReadOnlyList<Token> tokens,
        CompoundLookupPredicate isKnownCompound,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(normalizedText);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(isKnownCompound);

        if (tokens.Count < 3)
            return tokens;

        var merged = new List<Token>(tokens.Count);
        Span<char> buffer = stackalloc char[MaxCandidateChars];
        int i = 0;

        while (i < tokens.Count)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (TryMatchCompound(tokens, i, buffer, isKnownCompound, out int consumedCount, out int normalizedLength))
            {
                Token first = tokens[i];
                Token last = tokens[i + consumedCount - 1];
                var span = TextSpan.FromBounds(first.Span.Start, last.Span.End);
                string rawSlice = normalizedText.Substring(span.Start, span.Length);
                string normSlice = buffer[..normalizedLength].ToString();

                TokenTraits traits = FiniteStateLexer.ComputeWordTraits(rawSlice);
                if (first.HasTrait(TokenTraits.AdjacentToPrevious))
                    traits |= TokenTraits.AdjacentToPrevious;
                if (last.HasTrait(TokenTraits.AdjacentToNext))
                    traits |= TokenTraits.AdjacentToNext;

                merged.Add(new Token(rawSlice, normSlice, TokenKind.Word, span, traits: traits));
                i += consumedCount;
                continue;
            }

            merged.Add(tokens[i]);
            i++;
        }

        return merged;
    }

    private static bool TryMatchCompound(
        IReadOnlyList<Token> tokens,
        int startIndex,
        Span<char> buffer,
        CompoundLookupPredicate isKnownCompound,
        out int bestConsumedCount,
        out int bestNormalizedLength)
    {
        bestConsumedCount = 0;
        bestNormalizedLength = 0;

        if (tokens[startIndex].Kind != TokenKind.Word)
            return false;

        int maxTokenSpan = 1 + ((MaxJoinedSegments - 1) * 2);
        int limit = Math.Min(tokens.Count - startIndex, maxTokenSpan);
        if (limit < 3)
            return false;

        int charPos = 0;
        if (!TryAppendToken(tokens[startIndex].NormalizedText, buffer, ref charPos))
            return false;

        for (int offset = 1; offset + 1 < limit; offset += 2)
        {
            Token sep = tokens[startIndex + offset];
            Token nextWord = tokens[startIndex + offset + 1];

            if (!sep.HasTrait(TokenTraits.AdjacentToPrevious) ||
                !nextWord.HasTrait(TokenTraits.AdjacentToPrevious) ||
                sep.Kind != TokenKind.Punctuation ||
                !IsCompoundSeparator(sep.Text) ||
                nextWord.Kind != TokenKind.Word)
            {
                break;
            }

            string normalizedSep = sep.Text is "\u2010" or "\u2011" ? "-" : sep.Text;
            if (!TryAppendToken(normalizedSep, buffer, ref charPos) ||
                !TryAppendToken(nextWord.NormalizedText, buffer, ref charPos))
            {
                break;
            }

            if (isKnownCompound(buffer[..charPos]))
            {
                bestConsumedCount = offset + 2;
                bestNormalizedLength = charPos;
            }
        }

        return bestConsumedCount > 0;
    }

    private static bool IsCompoundSeparator(string text) =>
        text is "-" or "/" or "\u2010" or "\u2011";

    private static bool TryAppendToken(string value, Span<char> buffer, ref int cursor)
    {
        if (cursor + value.Length > buffer.Length)
            return false;

        value.AsSpan().CopyTo(buffer[cursor..]);
        cursor += value.Length;
        return true;
    }
}
