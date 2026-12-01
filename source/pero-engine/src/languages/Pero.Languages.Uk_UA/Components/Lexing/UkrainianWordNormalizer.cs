using System.Buffers;

namespace Pero.Languages.Uk_UA.Components.Lexing;

/// <summary>
/// Centralizes allocation-minimal Ukrainian lexical lookup normalization:
/// unifies apostrophes (’/ʼ -> '), strips combining acute stress marks (U+0301),
/// and normalizes Unicode/non-breaking hyphens (U+2010/U+2011 -> '-').
/// </summary>
public static class UkrainianWordNormalizer
{
    public const char CanonicalApostrophe = '\'';
    public const char CombiningAcuteAccent = '\u0301';

    private static readonly SearchValues<char> _normalizableChars =
        SearchValues.Create("’ʼ\u0301\u2010\u2011");

    public static bool NeedsNormalization(ReadOnlySpan<char> word) =>
        word.ContainsAny(_normalizableChars);

    public static string NormalizeForLexicon(string word)
    {
        ArgumentNullException.ThrowIfNull(word);

        ReadOnlySpan<char> span = word.AsSpan();
        if (!NeedsNormalization(span))
            return word;

        if (span.Length <= 128)
        {
            Span<char> buffer = stackalloc char[span.Length];
            int written = NormalizeForLexicon(span, buffer);
            return new string(buffer[..written]);
        }

        char[] heapBuffer = new char[span.Length];
        int count = NormalizeForLexicon(span, heapBuffer);
        return new string(heapBuffer, 0, count);
    }

    public static int NormalizeForLexicon(ReadOnlySpan<char> source, Span<char> destination)
    {
        int written = 0;

        for (int i = 0; i < source.Length; i++)
        {
            char c = source[i];
            if (c == CombiningAcuteAccent)
                continue;

            destination[written++] = c switch
            {
                '’' or 'ʼ' => CanonicalApostrophe,
                '\u2010' or '\u2011' => '-',
                _ => c
            };
        }

        return written;
    }

    public static string NormalizeLookupQuery(string word)
    {
        ArgumentNullException.ThrowIfNull(word);
        string lowered = word.Trim().ToLower(UkrainianLexer.UkCulture);
        return NormalizeForLexicon(lowered);
    }

    public static bool ContainsNonUkrainianChars(ReadOnlySpan<char> normalizedWord)
    {
        for (int i = 0; i < normalizedWord.Length; i++)
        {
            char c = normalizedWord[i];
            if (c is (>= 'а' and <= 'щ') or (>= 'ю' and <= 'я') or 'ь' or 'і' or 'ї' or 'є' or 'ґ' or '\'' or '’' or 'ʼ' or '-')
                continue;

            return true;
        }

        return false;
    }

    public static char DetectUserApostrophe(ReadOnlySpan<char> rawWord)
    {
        if (rawWord.Contains('’'))
            return '’';

        return rawWord.Contains('ʼ') ? 'ʼ' : CanonicalApostrophe;
    }

    public static string RestoreApostropheStyle(string suggestion, char userApostrophe) =>
        userApostrophe == CanonicalApostrophe
            ? suggestion
            : suggestion.Replace(CanonicalApostrophe, userApostrophe);
}
