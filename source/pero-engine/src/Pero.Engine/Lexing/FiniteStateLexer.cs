using System.Text;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Lexing;

/// <summary>
/// Deterministic finite-state lexer that separates <see cref="TokenKind.NewLine"/> from horizontal whitespace,
/// groups punctuation runs (while preserving atomic quotes/brackets), and precomputes <see cref="TokenTraits"/>.
/// </summary>
public sealed class FiniteStateLexer : ILexer
{
    private const char CombiningAcuteAccent = '\u0301';

    private readonly LexerOptions _options;

    public FiniteStateLexer(LexerOptions? options = null) =>
        _options = options ?? new LexerOptions();

    public IReadOnlyList<Token> Tokenize(IReadOnlyList<TextFragment> fragments, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(fragments);

        if (fragments.Count == 0)
            return [];

        var tokens = new List<Token>(fragments.Count * 4);

        foreach (TextFragment fragment in fragments)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (fragment.Kind == FragmentKind.ProtectedEntity)
            {
                tokens.Add(new Token(
                    fragment.Text,
                    fragment.Text,
                    TokenKind.ProtectedEntity,
                    fragment.Span,
                    entityKind: fragment.EntityKind));
                continue;
            }

            TokenizeProseFragment(fragment, tokens, cancellationToken);
        }

        AssignAdjacencyTraits(tokens);
        return tokens;
    }

    private void TokenizeProseFragment(TextFragment fragment, List<Token> output, CancellationToken cancellationToken)
    {
        string text = fragment.Text;
        int baseOffset = fragment.Span.Start;
        int cursor = 0;

        while (cursor < text.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            char currentChar = text[cursor];
            if (currentChar is '\r' or '\n')
            {
                int start = cursor;
                cursor = ConsumeNewLine(text, cursor);
                AddToken(text, start, cursor, baseOffset, TokenKind.NewLine, output);
                continue;
            }

            if (!Rune.TryGetRuneAt(text, cursor, out Rune rune))
                rune = new Rune(currentChar);

            int tokenStart = cursor;

            if (IsHorizontalWhitespace(rune))
            {
                cursor = ConsumeWhile(text, cursor, static r => IsHorizontalWhitespace(r));
                AddToken(text, tokenStart, cursor, baseOffset, TokenKind.Whitespace, output);
            }
            else if (Rune.IsDigit(rune))
            {
                cursor = ConsumeWhile(text, cursor, static r => Rune.IsDigit(r));
                AddToken(text, tokenStart, cursor, baseOffset, TokenKind.Number, output, TokenTraits.ContainsDigits);
            }
            else if (Rune.IsLetter(rune))
            {
                cursor = ConsumeWord(text, cursor);
                string value = text.Substring(tokenStart, cursor - tokenStart);
                string normalized = value.ToLower(_options.NormalizationCulture);
                TokenTraits traits = ComputeWordTraits(value);

                output.Add(new Token(
                    value,
                    normalized,
                    TokenKind.Word,
                    new TextSpan(baseOffset + tokenStart, cursor - tokenStart),
                    traits: traits));
            }
            else if (Rune.IsPunctuation(rune))
            {
                cursor = ConsumePunctuation(text, cursor, rune);
                AddToken(text, tokenStart, cursor, baseOffset, TokenKind.Punctuation, output);
            }
            else
            {
                cursor += rune.Utf16SequenceLength;
                AddToken(text, tokenStart, cursor, baseOffset, TokenKind.Symbol, output);
            }
        }
    }

    private int ConsumeWord(string text, int startCursor)
    {
        int cursor = startCursor;
        InternalWordCharacterPredicate? internalPredicate = _options.IsInternalWordCharacter;

        while (cursor < text.Length && Rune.TryGetRuneAt(text, cursor, out Rune next))
        {
            if (Rune.IsLetter(next) || (internalPredicate is not null && internalPredicate(text, cursor, next)))
                cursor += next.Utf16SequenceLength;
            else
                break;
        }

        return cursor;
    }

    private int ConsumePunctuation(string text, int cursor, Rune currentRune)
    {
        if (currentRune.IsBmp)
        {
            char c = (char)currentRune.Value;

            if (_options.AtomicPunctuationChars.Contains(c))
                return cursor + 1;

            if (c is '!' or '?' && _options.GroupExclamationAndQuestionRuns)
            {
                while (cursor < text.Length && text[cursor] is '!' or '?')
                    cursor++;

                return cursor;
            }

            if (c == '.' && _options.GroupEllipsisAndDotRuns)
            {
                while (cursor < text.Length && text[cursor] == '.')
                    cursor++;

                return cursor;
            }

            if (c == '-' && _options.GroupMultiHyphens)
            {
                while (cursor < text.Length && text[cursor] == '-')
                    cursor++;

                return cursor;
            }
        }

        return cursor + currentRune.Utf16SequenceLength;
    }

    private static int ConsumeNewLine(string text, int cursor)
    {
        if (text[cursor] == '\r')
        {
            cursor++;
            if (cursor < text.Length && text[cursor] == '\n')
                cursor++;

            return cursor;
        }

        return cursor + 1;
    }

    private static int ConsumeWhile(string text, int startCursor, Func<Rune, bool> predicate)
    {
        int cursor = startCursor;
        while (cursor < text.Length && Rune.TryGetRuneAt(text, cursor, out Rune next) && predicate(next))
            cursor += next.Utf16SequenceLength;

        return cursor;
    }

    private static bool IsHorizontalWhitespace(Rune rune) =>
        Rune.IsWhiteSpace(rune) && rune.Value is not '\r' and not '\n';

    private static void AddToken(
        string source,
        int start,
        int end,
        int baseOffset,
        TokenKind kind,
        List<Token> output,
        TokenTraits traits = TokenTraits.None)
    {
        string value = source.Substring(start, end - start);
        output.Add(new Token(value, value, kind, new TextSpan(baseOffset + start, end - start), traits: traits));
    }

    public static TokenTraits ComputeWordTraits(string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        TokenTraits traits = TokenTraits.None;
        bool firstLetterSeen = false;
        bool firstIsUpper = false;
        bool hasAnyUpper = false;
        bool hasAnyLower = false;
        bool hasInternalUpper = false;
        bool hasInternalLower = false;

        foreach (char c in value)
        {
            if (c == CombiningAcuteAccent)
            {
                traits |= TokenTraits.ContainsStressMark;
                continue;
            }

            if (c is '\'' or '’' or 'ʼ')
            {
                traits |= TokenTraits.ContainsApostrophe;
                continue;
            }

            if (c is '-' or '\u2010' or '\u2011')
            {
                traits |= TokenTraits.ContainsHyphen;
                continue;
            }

            if (char.IsDigit(c))
            {
                traits |= TokenTraits.ContainsDigits;
                continue;
            }

            if (!char.IsLetter(c))
                continue;

            if (IsCyrillicLetter(c))
            {
                traits |= TokenTraits.ContainsCyrillic;
                if (IsRussianOnlyCyrillic(c))
                    traits |= TokenTraits.ContainsRussianOnlyCyrillic;
            }
            else if (IsLatinLetter(c))
            {
                traits |= TokenTraits.ContainsLatin;
            }

            bool isUpper = char.IsUpper(c);
            bool isLower = char.IsLower(c);

            if (isUpper)
                hasAnyUpper = true;
            if (isLower)
                hasAnyLower = true;

            if (!firstLetterSeen)
            {
                firstLetterSeen = true;
                firstIsUpper = isUpper;
                if (isUpper)
                    traits |= TokenTraits.StartsUpper;
            }
            else
            {
                if (isUpper)
                    hasInternalUpper = true;
                if (isLower)
                    hasInternalLower = true;
            }
        }

        if (hasAnyUpper && !hasAnyLower)
            traits |= TokenTraits.AllUpper;
        else if (hasAnyLower && !hasAnyUpper)
            traits |= TokenTraits.AllLower;
        else if (firstLetterSeen && !firstIsUpper && hasInternalUpper && !hasInternalLower)
            traits |= TokenTraits.InvertedCase;
        else if ((firstIsUpper && hasInternalUpper && hasInternalLower) || (!firstIsUpper && hasInternalUpper))
            traits |= TokenTraits.MixedCase;

        return traits;
    }

    public static void AssignAdjacencyTraits(List<Token> tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        for (int i = 0; i < tokens.Count; i++)
        {
            Token current = tokens[i];
            if (!current.IsSignificant)
                continue;

            TokenTraits extra = TokenTraits.None;
            if (i > 0 && tokens[i - 1].IsSignificant && tokens[i - 1].Span.End == current.Span.Start)
                extra |= TokenTraits.AdjacentToPrevious;
            if (i + 1 < tokens.Count && tokens[i + 1].IsSignificant && current.Span.End == tokens[i + 1].Span.Start)
                extra |= TokenTraits.AdjacentToNext;

            if (extra != TokenTraits.None)
            {
                tokens[i] = new Token(
                    current.Text,
                    current.NormalizedText,
                    current.Kind,
                    current.Span,
                    current.DocumentIndex,
                    current.SentenceIndex,
                    current.EntityKind,
                    current.Traits | extra);
            }
        }
    }

    private static bool IsCyrillicLetter(char c) => c is (>= '\u0400' and <= '\u04FF') or (>= '\u0500' and <= '\u052F');
    private static bool IsRussianOnlyCyrillic(char c) => c is 'ы' or 'э' or 'ъ' or 'ё' or 'Ы' or 'Э' or 'Ъ' or 'Ё';
    private static bool IsLatinLetter(char c) => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
}
