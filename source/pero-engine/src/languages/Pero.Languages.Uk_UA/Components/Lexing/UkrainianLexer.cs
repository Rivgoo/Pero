using System.Buffers;
using System.Globalization;
using System.Text;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Engine.Lexing;

namespace Pero.Languages.Uk_UA.Components.Lexing;

/// <summary>
/// Ukrainian finite-state lexer handling word-internal apostrophes, combining acute stress marks (U+0301),
/// culture-aware lowercase normalization, grouped punctuation runs, and precomputed lexical traits.
/// </summary>
public sealed class UkrainianLexer : ILexer
{
    public static readonly CultureInfo UkCulture = new("uk-UA");

    private const int CombiningAcuteAccentCodePoint = 0x0301;

    private readonly FiniteStateLexer _innerLexer;

    public UkrainianLexer()
    {
        var options = new LexerOptions
        {
            NormalizationCulture = UkCulture,
            IsInternalWordCharacter = IsInternalWordChar,
            GroupExclamationAndQuestionRuns = true,
            GroupEllipsisAndDotRuns = true,
            GroupMultiHyphens = true
        };

        _innerLexer = new FiniteStateLexer(options);
    }

    public IReadOnlyList<Token> Tokenize(
        IReadOnlyList<TextFragment> fragments,
        CancellationToken cancellationToken = default) =>
        _innerLexer.Tokenize(fragments, cancellationToken);

    private static bool IsInternalWordChar(string text, int cursor, Rune rune)
    {
        if (rune.Value == CombiningAcuteAccentCodePoint)
        {
            return cursor > 0 &&
                   Rune.DecodeLastFromUtf16(text.AsSpan(0, cursor), out Rune prevRune, out _) == OperationStatus.Done &&
                   Rune.IsLetter(prevRune);
        }

        if (!IsApostrophe(rune))
            return false;

        if (cursor <= 0 || cursor + rune.Utf16SequenceLength >= text.Length)
            return false;

        return Rune.DecodeLastFromUtf16(text.AsSpan(0, cursor), out Rune beforeRune, out _) == OperationStatus.Done &&
               Rune.DecodeFromUtf16(text.AsSpan(cursor + rune.Utf16SequenceLength), out Rune nextRune, out _) == OperationStatus.Done &&
               Rune.IsLetter(beforeRune) &&
               Rune.IsLetter(nextRune);
    }

    private static bool IsApostrophe(Rune rune) =>
        rune.Value is '\'' or '’' or 'ʼ';
}
