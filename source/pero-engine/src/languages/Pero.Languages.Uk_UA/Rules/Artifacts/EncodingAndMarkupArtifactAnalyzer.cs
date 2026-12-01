using System.Collections.Frozen;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Artifacts;

/// <summary>
/// Pre-spelling analyzer detecting copy-pasted HTML entity leaks (TYP-M02: &amp;nbsp;, &amp;mdash;, &amp;quot;)
/// and UTF-8-interpreted-as-Windows-1251 mojibake (TYP-M01: "РџСЂРёРІС–С‚" -> "Привіт") using a pure-C#
/// zero-dependency CP1251 reverse table compatible with trimmed WASM AOT.
/// </summary>
public sealed class EncodingAndMarkupArtifactAnalyzer : BaseSentenceAnalyzer
{
    private static readonly UTF8Encoding _strictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private static readonly FrozenDictionary<char, byte> _cp1251ReverseMap = BuildCp1251ReverseMap();

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly ArtifactsProfile _profile;

    public EncodingAndMarkupArtifactAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        ArtifactsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(profile);

        _lexicon = lexicon;
        _profile = profile;
    }

    public override string Name => "EncodingAndMarkupArtifacts";
    public override AnalyzerPhase Phase => AnalyzerPhase.PreSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactMojibakeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactHtmlEntityId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        int skipUntil = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntil)
                continue;

            int htmlConsumed = TryDetectHtmlEntity(tokens, i, collector);
            if (htmlConsumed > 0)
            {
                skipUntil = i + htmlConsumed - 1;
                continue;
            }

            if (tokens[i].Kind is TokenKind.Whitespace or TokenKind.NewLine or TokenKind.ProtectedEntity)
                continue;

            int endIdx = i;
            while (endIdx + 1 < tokens.Count &&
                   tokens[endIdx + 1].HasTrait(TokenTraits.AdjacentToPrevious) &&
                   tokens[endIdx + 1].Kind != TokenKind.ProtectedEntity)
            {
                endIdx++;
            }

            if (TryDetectMojibakeChunk(tokens, i, endIdx, collector))
                skipUntil = endIdx;
        }
    }

    private int TryDetectHtmlEntity(IReadOnlyList<Token> tokens, int startIndex, IDiagnosticCollector collector)
    {
        if (tokens[startIndex].Text != "&" || _profile.HtmlEntityMap.Count == 0)
            return 0;

        int maxEnd = Math.Min(tokens.Count - 1, startIndex + 5);
        var sb = new StringBuilder("&");

        for (int j = startIndex + 1; j <= maxEnd; j++)
        {
            if (!tokens[j].HasTrait(TokenTraits.AdjacentToPrevious))
                break;

            sb.Append(tokens[j].Text);

            if (tokens[j].Text != ";")
                continue;

            string entity = sb.ToString();
            if (_profile.HtmlEntityMap.TryGetValue(entity, out string? decoded))
            {
                int count = j - startIndex + 1;
                Token[] chunk = SliceTokens(tokens, startIndex, count);
                var span = TextSpan.FromBounds(chunk[0].Span.Start, chunk[^1].Span.End);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactHtmlEntityId, decoded, confidence: 0.97f);
                collector.ClaimSpan(span);
                return count;
            }

            break;
        }

        return 0;
    }

    private bool TryDetectMojibakeChunk(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        IDiagnosticCollector collector)
    {
        int coreStart = startIndex;
        while (coreStart <= endIndex && IsOuterWrapperPunct(tokens[coreStart]))
            coreStart++;

        int coreEnd = endIndex;
        while (coreEnd >= coreStart && IsTrailingSentencePunct(tokens, coreEnd, coreStart))
            coreEnd--;

        if (coreStart > coreEnd)
            return false;

        int count = coreEnd - coreStart + 1;
        Token[] chunk = SliceTokens(tokens, coreStart, count);
        string raw = JoinTokens(chunk);

        if (raw.Length < 4 || raw.Length > 128)
            return false;

        if (!HasMojibakeLeadSignature(raw.AsSpan()))
            return false;

        string lowerRaw = UkrainianWordNormalizer.NormalizeForLexicon(raw.ToLower(UkrainianLexer.UkCulture));
        if (_lexicon.Contains(lowerRaw.AsSpan()))
            return false;

        if (!TryDecodeUtf8AsCp1251(raw.AsSpan(), out string decoded))
            return false;

        string decodedLower = UkrainianWordNormalizer.NormalizeForLexicon(decoded.ToLower(UkrainianLexer.UkCulture));
        if (decodedLower.Length < 2 || !_lexicon.Contains(decodedLower.AsSpan()))
            return false;

        string finalReplacement = decoded;
        if (IsSentenceInitialWord(tokens, coreStart) && char.IsLower(finalReplacement[0]))
            finalReplacement = char.ToUpper(finalReplacement[0], UkrainianLexer.UkCulture) + finalReplacement[1..];

        var span = TextSpan.FromBounds(chunk[0].Span.Start, chunk[^1].Span.End);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactMojibakeId, finalReplacement, confidence: 0.98f);
        collector.ClaimSpan(span);
        return true;
    }

    public static bool TryDecodeUtf8AsCp1251(ReadOnlySpan<char> mojibake, out string decoded)
    {
        decoded = string.Empty;
        if (mojibake.Length < 2 || mojibake.Length > 256)
            return false;

        Span<byte> rawBytes = stackalloc byte[mojibake.Length];
        for (int i = 0; i < mojibake.Length; i++)
        {
            char c = mojibake[i];
            if (c <= 0x7F)
            {
                rawBytes[i] = (byte)c;
            }
            else if (_cp1251ReverseMap.TryGetValue(c, out byte cpByte))
            {
                rawBytes[i] = cpByte;
            }
            else
            {
                return false;
            }
        }

        try
        {
            decoded = _strictUtf8.GetString(rawBytes);
            return decoded.Length > 0 && !string.Equals(decoded, mojibake.ToString(), StringComparison.Ordinal);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }
    }

    private static bool IsSentenceInitialWord(IReadOnlyList<Token> tokens, int coreStart)
    {
        for (int i = 0; i < coreStart; i++)
        {
            if (tokens[i].IsSignificant && !IsOuterWrapperPunct(tokens[i]))
                return false;
        }

        return true;
    }

    private static bool HasMojibakeLeadSignature(ReadOnlySpan<char> text)
    {
        int leadChars = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] is 'Р' or 'С' or 'Т')
                leadChars++;
        }

        return leadChars >= 2 && (leadChars * 5) >= (text.Length * 2);
    }

    private static bool IsOuterWrapperPunct(Token token) =>
        token.Kind == TokenKind.Punctuation &&
        token.Text is "(" or "[" or "{" or "«" or "\"" or "„" or "“";

    private static bool IsTrailingSentencePunct(IReadOnlyList<Token> tokens, int idx, int coreStart)
    {
        Token token = tokens[idx];
        if (token.Kind != TokenKind.Punctuation)
            return false;

        if (token.Text is not ("." or "," or "!" or "?" or ":" or ";" or ")" or "]" or "}" or "»" or "\"" or "”"))
            return false;

        // If preceded immediately by 'Р' or 'С' at the end of a CP1251 byte pair, keep punctuation inside the mojibake chunk
        if (idx > coreStart)
        {
            string prevText = tokens[idx - 1].Text;
            if (prevText.Length > 0 && prevText[^1] is 'Р' or 'С')
                return false;
        }

        return true;
    }

    private static Token[] SliceTokens(IReadOnlyList<Token> tokens, int start, int count)
    {
        var result = new Token[count];
        for (int i = 0; i < count; i++)
            result[i] = tokens[start + i];

        return result;
    }

    private static string JoinTokens(Token[] tokens)
    {
        if (tokens.Length == 1)
            return tokens[0].Text;

        var sb = new StringBuilder();
        for (int i = 0; i < tokens.Length; i++)
            sb.Append(tokens[i].Text);

        return sb.ToString();
    }

    /// <summary>
    /// Standard Unicode-to-Windows-1251 high-byte (0x80..0xFF) mapping table (zero external encoding provider dependency).
    /// </summary>
    private static FrozenDictionary<char, byte> BuildCp1251ReverseMap()
    {
        const string cp1251HighTable =
            "\u0402\u0403\u201A\u0453\u201E\u2026\u2020\u2021\u20AC\u2030\u0409\u2039\u040A\u040C\u040B\u040F" + // 0x80..0x8F
            "\u0452\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u0098\u2122\u0459\u203A\u045A\u045C\u045B\u045F" + // 0x90..0x9F
            "\u00A0\u040E\u045E\u0408\u00A4\u0490\u00A6\u00A7\u0401\u00A9\u0404\u00AB\u00AC\u00AD\u00AE\u0407" + // 0xA0..0xAF
            "\u00B0\u00B1\u0406\u0456\u0491\u00B5\u00B6\u00B7\u0451\u2116\u0454\u00BB\u0458\u0405\u0455\u0457" + // 0xB0..0xBF
            "АБВГДЕЖЗИЙКЛМНОП" + // 0xC0..0xCF
            "РСТУФХЦЧШЩЪЫЬЭЮЯ" + // 0xD0..0xDF
            "абвгдежзийклмноп" + // 0xE0..0xEF
            "рстуфхцчшщъыьэюя";  // 0xF0..0xFF

        var map = new Dictionary<char, byte>(128);
        for (int i = 0; i < cp1251HighTable.Length; i++)
            map[cp1251HighTable[i]] = (byte)(0x80 + i);

        return map.ToFrozenDictionary();
    }
}
