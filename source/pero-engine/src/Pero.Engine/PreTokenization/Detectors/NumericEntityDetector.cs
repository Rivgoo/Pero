using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.PreTokenization.Detectors;

public static partial class NumericEntityDetector
{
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
        yield return new BoundaryCheckedRegexDetector(65, EntityKind.Coordinates, CoordinatesPattern(), _coordTriggers);
        yield return new BoundaryCheckedRegexDetector(60, EntityKind.PhoneNumber, PhonePattern(), _phoneTriggers);
        yield return new RegexFragmentDetector(55, EntityKind.Date, DatePattern(), _dateTriggers);
        yield return new RegexFragmentDetector(52, EntityKind.Time, TimePattern(), _timeTriggers);
        yield return new RegexFragmentDetector(50, EntityKind.Currency, CurrencyPattern(), _currencyTriggers);
        yield return new RegexFragmentDetector(45, EntityKind.Dimensions, DimensionsPattern(), _dimensionTriggers);
        yield return new RegexFragmentDetector(40, EntityKind.HexColor, HexColorPattern(), _hexTriggers);
        yield return new RegexFragmentDetector(35, EntityKind.VersionNumber, VersionPattern(), _versionTriggers);
        yield return new BoundaryCheckedRegexDetector(30, EntityKind.Mention, MentionPattern(), _mentionTriggers);
    }

    private sealed class BoundaryCheckedRegexDetector(
        int priority,
        EntityKind entityKind,
        Regex regex,
        SearchValues<char>? triggerChars)
        : RegexFragmentDetector(priority, entityKind, regex, triggerChars)
    {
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
