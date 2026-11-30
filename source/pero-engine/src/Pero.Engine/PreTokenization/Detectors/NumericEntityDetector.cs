using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.PreTokenization.Detectors;

public static partial class NumericEntityDetector
{
    private static readonly SearchValues<char> _digits = SearchValues.Create("0123456789");
    private static readonly SearchValues<char> _coordTriggers = SearchValues.Create(",");
    private static readonly SearchValues<char> _phoneTriggers = SearchValues.Create("+-() ");
    private static readonly SearchValues<char> _dateTriggers = SearchValues.Create(".-/");
    private static readonly SearchValues<char> _timeTriggers = SearchValues.Create(":");
    private static readonly SearchValues<char> _currencyTriggers = SearchValues.Create("$£€¥₴₽");
    private static readonly SearchValues<char> _dimensionTriggers = SearchValues.Create("xX×");
    private static readonly SearchValues<char> _hexTriggers = SearchValues.Create("#");
    private static readonly SearchValues<char> _versionTriggers = SearchValues.Create(".");
    private static readonly SearchValues<char> _mentionTriggers = SearchValues.Create("@#");

    public static IEnumerable<ITextFragmentDetector> CreateDefaultDetectors()
    {
        yield return new BoundaryCheckedRegexDetector(65, EntityKind.Coordinates, CoordinatesPattern(), _coordTriggers, HasCoordinatesSignal);
        yield return new BoundaryCheckedRegexDetector(60, EntityKind.PhoneNumber, PhonePattern(), _phoneTriggers, HasPhoneSignal);
        yield return new SignalRegexFragmentDetector(55, EntityKind.Date, DatePattern(), _dateTriggers, HasDateSignal);
        yield return new SignalRegexFragmentDetector(52, EntityKind.Time, TimePattern(), _timeTriggers, HasTimeSignal);
        yield return new SignalRegexFragmentDetector(50, EntityKind.Currency, CurrencyPattern(), _currencyTriggers, HasDigitSignal);
        yield return new SignalRegexFragmentDetector(45, EntityKind.Dimensions, DimensionsPattern(), _dimensionTriggers, HasDigitSignal);
        yield return new SignalRegexFragmentDetector(40, EntityKind.HexColor, HexColorPattern(), _hexTriggers, HasHexSignal);
        yield return new SignalRegexFragmentDetector(35, EntityKind.VersionNumber, VersionPattern(), _versionTriggers, HasVersionSignal);
        yield return new BoundaryCheckedRegexDetector(30, EntityKind.Mention, MentionPattern(), _mentionTriggers, HasMentionSignal);
    }

    private static bool HasDigitSignal(ReadOnlySpan<char> text) => text.ContainsAny(_digits);

    private static bool HasCoordinatesSignal(ReadOnlySpan<char> text)
    {
        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] != ',')
                continue;

            int left = i - 1;
            while (left >= 0 && text[left] is ' ' or '\t')
                left--;

            if (left >= 0 && char.IsAsciiDigit(text[left]))
                return true;
        }

        return false;
    }

    private static bool HasPhoneSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 9)
            return false;

        int digitCount = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsAsciiDigit(text[i]) && ++digitCount >= 7)
                return true;
        }

        return false;
    }

    private static bool HasDateSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 6)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] is '.' or '-' or '/' && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasTimeSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 4)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == ':' && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasVersionSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 5)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '.' && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasHexSignal(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length - 3; i++)
        {
            if (text[i] == '#' && char.IsAsciiHexDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasMentionSignal(ReadOnlySpan<char> text)
    {
        for (int i = 0; i < text.Length - 1; i++)
        {
            if (text[i] is '@' or '#' && (char.IsAsciiLetterOrDigit(text[i + 1]) || text[i + 1] == '_'))
                return true;
        }

        return false;
    }

    private sealed class SignalRegexFragmentDetector(
        int priority,
        EntityKind entityKind,
        Regex regex,
        SearchValues<char> triggerChars,
        Func<ReadOnlySpan<char>, bool> signalPredicate)
        : RegexFragmentDetector(priority, entityKind, regex, triggerChars)
    {
        protected override bool HasPatternSignal(ReadOnlySpan<char> text) => signalPredicate(text);
    }

    private sealed class BoundaryCheckedRegexDetector(
        int priority,
        EntityKind entityKind,
        Regex regex,
        SearchValues<char>? triggerChars,
        Func<ReadOnlySpan<char>, bool> signalPredicate)
        : RegexFragmentDetector(priority, entityKind, regex, triggerChars)
    {
        protected override bool HasPatternSignal(ReadOnlySpan<char> text) => signalPredicate(text);

        protected override bool ShouldAcceptMatch(ReadOnlySpan<char> text, int index, int length) =>
            index == 0 || !char.IsLetterOrDigit(text[index - 1]);
    }

    [GeneratedRegex(
        @"[-+]?(?:[1-8]?\d(?:\.\d+)?|90(?:\.0+)?)\s*,\s*[-+]?(?:180(?:\.0+)?|(?:1[0-7]\d|[1-9]?\d)(?:\.\d+)?)\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex CoordinatesPattern();

    [GeneratedRegex(
        @"(?:\+?\d{1,3}[\s-]?)?\(?\d{2,4}\)?[\s-]?\d{3}[\s-]?\d{2}[\s-]?\d{2}\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex PhonePattern();

    [GeneratedRegex(
        @"\b(?:[0-3]?\d[.\-/][0-1]?\d[.\-/](?:19|20)?\d{2}|(?:19|20)\d{2}[.\-/][0-1]?\d[.\-/][0-3]?\d)\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex DatePattern();

    [GeneratedRegex(
        @"\b(?:[01]?[0-9]|2[0-3]):[0-5][0-9](?::[0-5][0-9])?(?:\s?[AaPp][Mm])?\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex TimePattern();

    [GeneratedRegex(
        @"(?:[$£€¥]\s?\d{1,3}(?:[,\s]?\d{3})*(?:\.\d{2})?|\b\d{1,3}(?:[,\s]?\d{3})*(?:,\d{2})?\s?[₴₽$€£¥])",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex CurrencyPattern();

    [GeneratedRegex(
        @"\b\d{1,5}\s?[xX×]\s?\d{1,5}(?:\s?[xX×]\s?\d{1,5})?\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex DimensionsPattern();

    [GeneratedRegex(
        @"#(?:[0-9a-fA-F]{3}){1,2}\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex HexColorPattern();

    [GeneratedRegex(
        @"\bv?\d+\.\d+\.\d+(?:-[a-zA-Z0-9.]+)?\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex VersionPattern();

    [GeneratedRegex(
        @"[@#][a-zA-Z0-9_]+\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex MentionPattern();
}
