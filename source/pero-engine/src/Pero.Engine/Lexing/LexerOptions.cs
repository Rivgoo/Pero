using System.Globalization;
using System.Text;

namespace Pero.Engine.Lexing;

public delegate bool InternalWordCharacterPredicate(string text, int cursor, Rune rune);

public sealed class LexerOptions
{
    public static IReadOnlySet<char> DefaultAtomicPunctuation { get; } = new HashSet<char>
    {
        '(', ')', '[', ']', '{', '}',
        '«', '»', '„', '“', '”', '"', '\'', '‘', '’',
        ',', ';', ':', '/', '—', '–', '…'
    };

    public CultureInfo NormalizationCulture { get; init; } = CultureInfo.InvariantCulture;
    public InternalWordCharacterPredicate? IsInternalWordCharacter { get; init; }
    public bool GroupExclamationAndQuestionRuns { get; init; } = true;
    public bool GroupEllipsisAndDotRuns { get; init; } = true;
    public bool GroupMultiHyphens { get; init; } = true;
    public IReadOnlySet<char> AtomicPunctuationChars { get; init; } = DefaultAtomicPunctuation;
}
