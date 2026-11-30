using System.Buffers;
using System.Text.RegularExpressions;
using Pero.Core.Document;
using Pero.Core.Pipeline;

namespace Pero.Engine.PreTokenization.Detectors;

public static partial class NetworkIdentifierDetector
{
    private static readonly SearchValues<char> _guidTriggers = SearchValues.Create("-");
    private static readonly SearchValues<char> _macTriggers = SearchValues.Create(":-");
    private static readonly SearchValues<char> _ipTriggers = SearchValues.Create(".");
    private static readonly SearchValues<char> _cryptoTriggers = SearchValues.Create("013b");

    public static IEnumerable<ITextFragmentDetector> CreateDefaultDetectors()
    {
        yield return new SignalRegexFragmentDetector(80, EntityKind.CryptoWallet, CryptoWalletPattern(), _cryptoTriggers, HasCryptoSignal);
        yield return new SignalRegexFragmentDetector(78, EntityKind.Guid, GuidPattern(), _guidTriggers, HasGuidSignal);
        yield return new SignalRegexFragmentDetector(76, EntityKind.MacAddress, MacPattern(), _macTriggers, HasMacSignal);
        yield return new SignalRegexFragmentDetector(74, EntityKind.IpAddress, IpPattern(), _ipTriggers, HasIpSignal);
    }

    private static bool HasCryptoSignal(ReadOnlySpan<char> text) => text.Length >= 26;

    private static bool HasGuidSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 36)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '-' && char.IsAsciiHexDigit(text[i - 1]) && char.IsAsciiHexDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasMacSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 17)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] is ':' or '-' && char.IsAsciiHexDigit(text[i - 1]) && char.IsAsciiHexDigit(text[i + 1]))
                return true;
        }

        return false;
    }

    private static bool HasIpSignal(ReadOnlySpan<char> text)
    {
        if (text.Length < 7)
            return false;

        for (int i = 1; i < text.Length - 1; i++)
        {
            if (text[i] == '.' && char.IsAsciiDigit(text[i - 1]) && char.IsAsciiDigit(text[i + 1]))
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

    [GeneratedRegex(
        @"\b(?:1[a-km-zA-HJ-NP-Z1-9]{25,34}|3[a-km-zA-HJ-NP-Z1-9]{25,34}|bc1[a-zA-HJ-NP-Z0-9]{39,59}|0x[a-fA-F0-9]{40})\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex CryptoWalletPattern();

    [GeneratedRegex(
        @"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex GuidPattern();

    [GeneratedRegex(
        @"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex MacPattern();

    [GeneratedRegex(
        @"\b(?:(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\.){3}(?:25[0-5]|2[0-4][0-9]|[01]?[0-9][0-9]?)\b",
        RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 50)]
    private static partial Regex IpPattern();
}
