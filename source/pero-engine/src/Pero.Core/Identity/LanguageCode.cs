using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;

namespace Pero.Core.Identity;

/// <summary>
/// Canonical BCP-47 language tag value object (e.g., "uk-UA", "en-US").
/// </summary>
public readonly record struct LanguageCode
{
    private LanguageCode(string canonicalValue) => Value = canonicalValue;

    public static LanguageCode UkUa { get; } = new("uk-UA");
    public static LanguageCode EnUs { get; } = new("en-US");

    public string Value { get; }

    public string PrimaryLanguage
    {
        get
        {
            int dashIndex = Value.IndexOf('-');
            return dashIndex >= 0 ? Value[..dashIndex] : Value;
        }
    }

    public static Result<LanguageCode> Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return EngineErrors.InvalidLanguageCode(raw ?? "<null>");

        string trimmed = raw.Trim();
        string[] parts = trimmed.Replace('_', '-').Split('-', StringSplitOptions.None);

        if (parts.Length is < 1 or > 4)
            return EngineErrors.InvalidLanguageCode(raw);

        string primary = parts[0];
        if (!IsValidPrimarySubtag(primary))
            return EngineErrors.InvalidLanguageCode(raw);

        Span<string> normalizedParts = new string[parts.Length];
        normalizedParts[0] = primary.ToLowerInvariant();

        for (int i = 1; i < parts.Length; i++)
        {
            string subtag = parts[i];
            if (!IsValidSecondarySubtag(subtag))
                return EngineErrors.InvalidLanguageCode(raw);

            if (subtag.Length == 4 && IsAllAsciiLetters(subtag))
                normalizedParts[i] = char.ToUpperInvariant(subtag[0]) + subtag[1..].ToLowerInvariant();
            else if (subtag.Length == 2 && IsAllAsciiLetters(subtag))
                normalizedParts[i] = subtag.ToUpperInvariant();
            else
                normalizedParts[i] = subtag.ToLowerInvariant();
        }

        string canonical = parts.Length == 1
            ? normalizedParts[0]
            : string.Join('-', normalizedParts.ToArray());

        return Result<LanguageCode>.Ok(new LanguageCode(canonical));
    }

    public override string ToString() => Value;

    private static bool IsValidPrimarySubtag(string s) =>
        s.Length is >= 2 and <= 3 && IsAllAsciiLetters(s);

    private static bool IsValidSecondarySubtag(string s)
    {
        if (s.Length is < 2 or > 8)
            return false;

        foreach (char c in s)
            if (!char.IsAsciiLetterOrDigit(c))
                return false;

        return true;
    }

    private static bool IsAllAsciiLetters(string s)
    {
        foreach (char c in s)
            if (!char.IsAsciiLetter(c))
                return false;

        return true;
    }
}
