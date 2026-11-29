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
        yield return new RegexFragmentDetector(80, EntityKind.CryptoWallet, CryptoWalletPattern(), _cryptoTriggers);
        yield return new RegexFragmentDetector(78, EntityKind.Guid, GuidPattern(), _guidTriggers);
        yield return new RegexFragmentDetector(76, EntityKind.MacAddress, MacPattern(), _macTriggers);
        yield return new RegexFragmentDetector(74, EntityKind.IpAddress, IpPattern(), _ipTriggers);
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
