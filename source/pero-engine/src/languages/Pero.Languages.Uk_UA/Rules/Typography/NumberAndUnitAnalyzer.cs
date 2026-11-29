using System.Text;
using System.Text.RegularExpressions;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Structure;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Typography;

/// <summary>
/// Validates Ukrainian spacing around units and percent signs, ordinal hyphenation endings (both unhyphenated and wrong suffixes),
/// en-dash numeric ranges (fixing the legacy self-flagging loop), and Cyrillic-corrupted Roman numerals.
/// </summary>
public sealed partial class NumberAndUnitAnalyzer : BaseSentenceAnalyzer
{
    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly NumbersUnitsProfile _profile;
    private readonly IUkrainianSegmentationProfile _segmentationProfile;

    public NumberAndUnitAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        NumbersUnitsProfile profile,
        IUkrainianSegmentationProfile segmentationProfile)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(segmentationProfile);

        _lexicon = lexicon;
        _profile = profile;
        _segmentationProfile = segmentationProfile;
    }

    public override string Name => "NumbersAndUnits";

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumMissingSpaceUnitId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumMissingSpacePercentId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumMissingHyphenEndingId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumWrongEndingId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumSpacedRangeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumWrongDashRangeId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.NumRomanCyrillicId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex)
                continue;

            Token token = tokens[i];

            if (token.Kind == TokenKind.Number)
            {
                int rangeConsumed = CheckSpacedRange(tokens, i, collector);
                if (rangeConsumed > 0)
                {
                    skipUntilIndex = i + rangeConsumed;
                    continue;
                }

                int adjConsumed = CheckAdjacentTokens(tokens, i, collector);
                if (adjConsumed > 0)
                    skipUntilIndex = i + adjConsumed;
            }
            else if (token.Kind == TokenKind.Word)
            {
                CheckRomanNumeral(sentence, token, collector);
            }
        }
    }

    private int CheckSpacedRange(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        if (i + 4 >= tokens.Count)
            return 0;

        if (tokens[i + 1].Kind != TokenKind.Whitespace ||
            tokens[i + 2].Kind != TokenKind.Punctuation ||
            !IsAnyDash(tokens[i + 2].Text) ||
            tokens[i + 3].Kind != TokenKind.Whitespace ||
            tokens[i + 4].Kind != TokenKind.Number)
        {
            return 0;
        }

        Token[] chunk = [tokens[i], tokens[i + 1], tokens[i + 2], tokens[i + 3], tokens[i + 4]];
        string suggestion = $"{tokens[i].Text}–{tokens[i + 4].Text}";
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.NumSpacedRangeId, suggestion);
        return 4;
    }

    private int CheckAdjacentTokens(IReadOnlyList<Token> tokens, int i, IDiagnosticCollector collector)
    {
        if (i + 1 >= tokens.Count)
            return 0;

        Token current = tokens[i];
        Token next = tokens[i + 1];

        if (!next.HasTrait(TokenTraits.AdjacentToPrevious))
            return 0;

        if (next.Kind is TokenKind.Punctuation or TokenKind.Symbol)
        {
            if (next.Text is "%" or "‰")
            {
                ReportReplacement(
                    collector,
                    [current, next],
                    UkrainianRuleCatalog.NumMissingSpacePercentId,
                    $"{current.Text} {next.Text}");
                return 1;
            }

            if (next.Text == "-" &&
                i + 2 < tokens.Count &&
                tokens[i + 2].HasTrait(TokenTraits.AdjacentToPrevious) &&
                tokens[i + 2].Kind == TokenKind.Word &&
                _profile.EndingFixes.TryGetValue(tokens[i + 2].Text, out string? hyphenatedFix))
            {
                ReportReplacement(
                    collector,
                    [current, next, tokens[i + 2]],
                    UkrainianRuleCatalog.NumWrongEndingId,
                    $"{current.Text}-{hyphenatedFix}");
                return 2;
            }

            // En-dash ("–") is already the valid Ukrainian numeric range character and must never be flagged.
            if (IsWrongRangeDash(next.Text) && i + 2 < tokens.Count)
            {
                Token nextNext = tokens[i + 2];
                if (nextNext.HasTrait(TokenTraits.AdjacentToPrevious) && nextNext.Kind == TokenKind.Number)
                {
                    ReportReplacement(
                        collector,
                        [current, next, nextNext],
                        UkrainianRuleCatalog.NumWrongDashRangeId,
                        $"{current.Text}–{nextNext.Text}");
                    return 2;
                }
            }

            return 0;
        }

        if (next.Kind == TokenKind.Word)
        {
            string word = next.Text;

            if (_profile.EndingFixes.TryGetValue(word, out string? correctEnding))
            {
                ReportReplacement(
                    collector,
                    [current, next],
                    UkrainianRuleCatalog.NumWrongEndingId,
                    $"{current.Text}-{correctEnding}");
                return 1;
            }

            if (_profile.ValidShortEndings.Contains(word))
            {
                ReportReplacement(
                    collector,
                    [current, next],
                    UkrainianRuleCatalog.NumMissingHyphenEndingId,
                    $"{current.Text}-{word}");
                return 1;
            }

            if (ShouldSkipUnitSpaceCheck(tokens, i, next))
                return 1;

            ReportReplacement(
                collector,
                [current, next],
                UkrainianRuleCatalog.NumMissingSpaceUnitId,
                $"{current.Text} {next.Text}");
            return 1;
        }

        return 0;
    }

    private bool ShouldSkipUnitSpaceCheck(IReadOnlyList<Token> tokens, int numIndex, Token unitToken)
    {
        if (IsPrecedingLetterAdjacent(tokens, numIndex))
            return true;

        if (unitToken.HasTrait(TokenTraits.ContainsLatin) &&
            _profile.AlphanumericUnitExceptions.Contains(unitToken.Text))
        {
            return true;
        }

        return false;
    }

    private static bool IsPrecedingLetterAdjacent(IReadOnlyList<Token> tokens, int numIndex) =>
        numIndex > 0 &&
        tokens[numIndex].HasTrait(TokenTraits.AdjacentToPrevious) &&
        tokens[numIndex - 1].Kind == TokenKind.Word;

    private void CheckRomanNumeral(Sentence sentence, Token token, IDiagnosticCollector collector)
    {
        if (!token.HasTrait(TokenTraits.AllUpper) || token.Text.Length == 0)
            return;

        bool hasCyrillic = false;
        var sb = new StringBuilder(token.Text.Length);

        foreach (char c in token.Text)
        {
            if (_profile.CyrillicToLatinRoman.TryGetValue(c, out char latin))
            {
                hasCyrillic = true;
                sb.Append(latin);
            }
            else if (_profile.ValidLatinRomanChars.Contains(c))
            {
                sb.Append(c);
            }
            else
            {
                return;
            }
        }

        if (!hasCyrillic)
            return;

        string translated = sb.ToString();
        if (!RomanNumeralRegex().IsMatch(translated))
            return;

        bool hasRomanContext = HasRomanContextNeighbor(sentence, token);

        if (IsAmbiguousShortAbbreviation(token) && !hasRomanContext)
            return;

        bool bypassLexiconCollision = hasRomanContext && token.Text.Length >= 2;
        if (!bypassLexiconCollision && HasValidNonBadLexiconEntry(token.NormalizedText))
            return;

        ReportReplacement(collector, token, UkrainianRuleCatalog.NumRomanCyrillicId, translated);
    }

    private bool HasValidNonBadLexiconEntry(string normalizedWord)
    {
        IReadOnlyList<MorphologicalEntry> entries = _lexicon.Analyze(normalizedWord);
        if (entries.Count == 0)
            return false;

        for (int i = 0; i < entries.Count; i++)
        {
            if (entries[i].Tag is not UkMorphologyTag ukTag || (ukTag.Features & GrammarFeatures.Bad) == 0)
                return true;
        }

        return false;
    }

    private bool IsAmbiguousShortAbbreviation(Token token) =>
        token.Text.Length <= 2 &&
        (_segmentationProfile.UnitAbbreviations.Contains(token.NormalizedText) ||
         _segmentationProfile.StructuralAbbreviations.Contains(token.NormalizedText));

    private bool HasRomanContextNeighbor(Sentence sentence, Token token)
    {
        Token? prev = sentence.GetPreviousSignificantToken(token);
        if (prev is { Kind: TokenKind.Word } && _profile.RomanContextKeywords.Contains(prev.NormalizedText))
            return true;

        Token? next = sentence.GetNextSignificantToken(token);
        if (next is { Kind: TokenKind.Word } && _profile.RomanContextKeywords.Contains(next.NormalizedText))
            return true;

        return false;
    }

    private static bool IsAnyDash(string text) => text is "-" or "—" or "–";
    private static bool IsWrongRangeDash(string text) => text is "-" or "—";

    [GeneratedRegex(
        "^M{0,4}(?:CM|CD|D?C{0,3})(?:XC|XL|L?X{0,3})(?:IX|IV|V?I{0,3})$",
        RegexOptions.IgnoreCase | RegexOptions.NonBacktracking,
        matchTimeoutMilliseconds: 25)]
    private static partial Regex RomanNumeralRegex();
}
