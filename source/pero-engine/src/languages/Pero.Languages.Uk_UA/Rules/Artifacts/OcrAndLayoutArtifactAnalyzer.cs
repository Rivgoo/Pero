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
/// Pre-spelling detector for wrong keyboard layout (including layout-mapped boundary punctuation such as ';bnnz' -> 'життя'),
/// mixed Cyrillic/Latin homoglyphs, OCR digit substitutions, stray symbol intrusions, and spaced-out words.
/// </summary>
public sealed class OcrAndLayoutArtifactAnalyzer : BaseSentenceAnalyzer
{
    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly ArtifactsProfile _profile;

    public OcrAndLayoutArtifactAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        ArtifactsProfile profile)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(profile);

        _lexicon = lexicon;
        _profile = profile;
    }

    public override string Name => "OcrAndLayoutArtifacts";
    public override AnalyzerPhase Phase => AnalyzerPhase.PreSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactWrongLayoutId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactHomoglyphId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactOcrDigitId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactStraySymbolId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactSpacedWordId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        bool sentenceHasCyrillic = HasCyrillicContext(tokens);
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex)
                continue;

            int spacedConsumed = TryCheckSpacedWord(tokens, i, collector);
            if (spacedConsumed > 0)
            {
                skipUntilIndex = i + spacedConsumed - 1;
                continue;
            }

            int endIndex = i;
            while (endIndex + 1 < tokens.Count && tokens[endIndex + 1].HasTrait(TokenTraits.AdjacentToPrevious))
                endIndex++;

            CheckChunkRange(tokens, i, endIndex, sentenceHasCyrillic, context, collector);
            skipUntilIndex = endIndex;
        }
    }

    private int TryCheckSpacedWord(IReadOnlyList<Token> tokens, int startIndex, IDiagnosticCollector collector)
    {
        Token first = tokens[startIndex];
        if (first.Kind != TokenKind.Word || first.Text.Length != 1)
            return 0;

        var sb = new StringBuilder(first.Text);
        int currentIndex = startIndex;

        while (currentIndex + 2 < tokens.Count &&
               tokens[currentIndex + 1].Kind == TokenKind.Whitespace &&
               tokens[currentIndex + 2].Kind == TokenKind.Word &&
               tokens[currentIndex + 2].Text.Length == 1 &&
               char.IsLetter(tokens[currentIndex + 2].Text[0]))
        {
            if (currentIndex + 3 < tokens.Count && tokens[currentIndex + 3].Text == ".")
                break;

            sb.Append(tokens[currentIndex + 2].Text);
            currentIndex += 2;
        }

        int lettersCount = ((currentIndex - startIndex) / 2) + 1;
        if (lettersCount < 4)
            return 0;

        string candidate = sb.ToString();
        string lowerCandidate = candidate.ToLower(UkrainianLexer.UkCulture);
        if (!_lexicon.Contains(lowerCandidate.AsSpan()))
            return 0;

        int consumed = currentIndex - startIndex + 1;
        var span = TextSpan.FromBounds(first.Span.Start, tokens[currentIndex].Span.End);
        string suggestion = MatchCapitalization(lowerCandidate, candidate);

        var chunk = new Token[consumed];
        for (int k = 0; k < consumed; k++)
            chunk[k] = tokens[startIndex + k];

        ReportFixes(collector, chunk, UkrainianRuleCatalog.ArtifactSpacedWordId, [SuggestedFix.Merge(span, suggestion, 0.92f)]);
        collector.ClaimSpan(span);
        return consumed;
    }

    private void CheckChunkRange(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        bool sentenceHasCyrillic,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        int coreStart = startIndex;
        while (coreStart <= endIndex && IsBoundaryToken(tokens[coreStart]))
            coreStart++;

        int coreEnd = endIndex;
        while (coreEnd >= coreStart && IsBoundaryToken(tokens[coreEnd]))
            coreEnd--;

        if (coreStart > coreEnd)
            return;

        Token[] coreTokens = SliceRange(tokens, coreStart, coreEnd);
        string originalText = JoinTokens(coreTokens);

        if (coreTokens.Length == 1 && coreTokens[0].Kind == TokenKind.ProtectedEntity)
            return;

        if (originalText.Length >= 2 &&
            _lexicon.IsKnownWord(
                originalText.ToLower(UkrainianLexer.UkCulture).AsSpan(),
                context.UserLexicon,
                context.Profile.SessionIgnoredWords))
        {
            return;
        }

        var span = TextSpan.FromBounds(coreTokens[0].Span.Start, coreTokens[^1].Span.End);

        if (originalText.Length >= 2 &&
            TryHandleWrongLayout(coreTokens, originalText, span, sentenceHasCyrillic, collector))
        {
            return;
        }

        if ((coreStart > startIndex || coreEnd < endIndex) &&
            !_profile.LatinExclusionWords.Contains(originalText) &&
            TryHandleExpandedLayout(tokens, startIndex, endIndex, coreStart, coreEnd, sentenceHasCyrillic, context, collector))
        {
            return;
        }

        if (originalText.Length < 2)
            return;

        if (TryHandleHomoglyphs(coreTokens, originalText, span, collector))
            return;

        if (TryHandleOcrDigits(coreTokens, originalText, span, collector))
            return;

        TryHandleStrayIntrusion(coreTokens, originalText, span, collector);
    }

    private bool TryHandleExpandedLayout(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        int coreStart,
        int coreEnd,
        bool sentenceHasCyrillic,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        int leftLimit = coreStart;
        while (leftLimit > startIndex && IsLayoutMappedBoundaryToken(tokens[leftLimit - 1]))
            leftLimit--;

        int rightLimit = coreEnd;
        while (rightLimit < endIndex && IsLayoutMappedBoundaryToken(tokens[rightLimit + 1]))
            rightLimit++;

        if (leftLimit == coreStart && rightLimit == coreEnd)
            return false;

        if (leftLimit < coreStart &&
            TryMatchLayoutRange(tokens, leftLimit, coreEnd, sentenceHasCyrillic, context, collector))
        {
            return true;
        }

        if (rightLimit > coreEnd &&
            TryMatchLayoutRange(tokens, coreStart, rightLimit, sentenceHasCyrillic, context, collector))
        {
            return true;
        }

        if (leftLimit < coreStart && rightLimit > coreEnd &&
            TryMatchLayoutRange(tokens, leftLimit, rightLimit, sentenceHasCyrillic, context, collector))
        {
            return true;
        }

        return false;
    }

    private bool TryMatchLayoutRange(
        IReadOnlyList<Token> tokens,
        int fromIndex,
        int toIndex,
        bool sentenceHasCyrillic,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        Token[] expandedTokens = SliceRange(tokens, fromIndex, toIndex);
        string expandedText = JoinTokens(expandedTokens);

        if (expandedText.Length < 2)
            return false;

        if (_lexicon.IsKnownWord(
                expandedText.ToLower(UkrainianLexer.UkCulture).AsSpan(),
                context.UserLexicon,
                context.Profile.SessionIgnoredWords))
        {
            return false;
        }

        var span = TextSpan.FromBounds(expandedTokens[0].Span.Start, expandedTokens[^1].Span.End);
        return TryHandleWrongLayout(expandedTokens, expandedText, span, sentenceHasCyrillic, collector);
    }

    private bool TryHandleWrongLayout(
        Token[] chunk,
        string originalText,
        TextSpan span,
        bool sentenceHasCyrillic,
        IDiagnosticCollector collector)
    {
        if (!IsEntirelyLatinLayout(originalText) || _profile.LatinExclusionWords.Contains(originalText))
            return false;

        bool meetsLength = originalText.Length >= _profile.MinUnconditionalLayoutLength ||
                           (originalText.Length >= _profile.MinContextualLayoutLength && sentenceHasCyrillic);

        if (!meetsLength)
            return false;

        string mapped = MapLayout(originalText);
        string mappedLower = mapped.ToLower(UkrainianLexer.UkCulture);
        if (!_lexicon.Contains(mappedLower.AsSpan()))
            return false;

        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, mapped, confidence: 0.95f);
        collector.ClaimSpan(span);
        return true;
    }

    private bool TryHandleHomoglyphs(
        Token[] chunk,
        string originalText,
        TextSpan span,
        IDiagnosticCollector collector)
    {
        if (!HasMixedScripts(originalText))
            return false;

        if (!TryMapHomoglyphs(originalText, out string mapped))
            return false;

        string mappedLower = mapped.ToLower(UkrainianLexer.UkCulture);
        if (!_lexicon.Contains(mappedLower.AsSpan()))
            return false;

        string suggestion = MatchCapitalization(mapped, originalText);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactHomoglyphId, suggestion, confidence: 0.95f);
        collector.ClaimSpan(span);
        return true;
    }

    private bool TryHandleOcrDigits(
        Token[] chunk,
        string originalText,
        TextSpan span,
        IDiagnosticCollector collector)
    {
        bool hasLetters = false;
        bool hasNumbers = false;

        for (int i = 0; i < chunk.Length; i++)
        {
            if (chunk[i].Kind == TokenKind.Word)
                hasLetters = true;
            else if (chunk[i].Kind == TokenKind.Number)
                hasNumbers = true;
        }

        if (!hasLetters || !hasNumbers)
            return false;

        if (!TryMapOcrDigits(originalText, out string mapped))
            return false;

        string suggestion = MatchCapitalization(mapped, originalText);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactOcrDigitId, suggestion, confidence: 0.90f);
        collector.ClaimSpan(span);
        return true;
    }

    private void TryHandleStrayIntrusion(
        Token[] chunk,
        string originalText,
        TextSpan span,
        IDiagnosticCollector collector)
    {
        if (chunk.Length < 3 || chunk[0].Kind != TokenKind.Word || chunk[^1].Kind != TokenKind.Word)
            return;

        var sb = new StringBuilder(originalText.Length);
        for (int i = 0; i < chunk.Length; i++)
        {
            if (chunk[i].Kind == TokenKind.Word)
                sb.Append(chunk[i].Text);
        }

        string cleaned = sb.ToString();
        if (cleaned.Length <= 2 || cleaned.Length >= originalText.Length)
            return;

        if (!_lexicon.Contains(cleaned.ToLower(UkrainianLexer.UkCulture).AsSpan()))
            return;

        string suggestion = MatchCapitalization(cleaned, originalText);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactStraySymbolId, suggestion, confidence: 0.85f);
        collector.ClaimSpan(span);
    }

    private bool TryMapOcrDigits(string text, out string result)
    {
        result = string.Empty;
        var sb = new StringBuilder(text);
        bool hasReplacements = false;

        for (int i = 0; i < sb.Length; i++)
        {
            if (!char.IsDigit(sb[i]))
                continue;

            if (_profile.OcrDigitMap.TryGetValue(sb[i], out OcrDigitReplacement? replacement))
            {
                bool isUpper = i > 0 ? char.IsUpper(text[i - 1]) : (i + 1 < text.Length && char.IsUpper(text[i + 1]));
                sb[i] = isUpper ? replacement.Upper : replacement.Lower;
                hasReplacements = true;
            }
        }

        if (!hasReplacements && !text.Contains('1'))
            return false;

        string candidate = sb.ToString();
        if (!candidate.Contains('1'))
        {
            if (_lexicon.Contains(candidate.ToLower(UkrainianLexer.UkCulture).AsSpan()))
            {
                result = candidate;
                return true;
            }

            return false;
        }

        for (int i = 0; i < _profile.AmbiguousOneReplacements.Count; i++)
        {
            string replaced = candidate.Replace('1', _profile.AmbiguousOneReplacements[i]);
            if (_lexicon.Contains(replaced.ToLower(UkrainianLexer.UkCulture).AsSpan()))
            {
                result = replaced;
                return true;
            }
        }

        return false;
    }

    private string MapLayout(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
            sb.Append(_profile.LayoutMap.TryGetValue(c, out char mapped) ? mapped : c);

        return sb.ToString();
    }

    private bool TryMapHomoglyphs(string text, out string mapped)
    {
        mapped = string.Empty;
        var sb = new StringBuilder(text.Length);
        bool hasReplacements = false;

        foreach (char c in text)
        {
            if (IsLatin(c))
            {
                if (_profile.HomoglyphMap.TryGetValue(c, out char cyr))
                {
                    sb.Append(cyr);
                    hasReplacements = true;
                }
                else
                {
                    return false;
                }
            }
            else
            {
                sb.Append(c);
            }
        }

        if (!hasReplacements)
            return false;

        mapped = sb.ToString();
        return true;
    }

    private bool IsLayoutMappedBoundaryToken(Token token) =>
        token.Kind == TokenKind.Punctuation &&
        token.Text.Length == 1 &&
        _profile.LayoutMap.ContainsKey(token.Text[0]);

    private static Token[] SliceRange(IReadOnlyList<Token> tokens, int fromIndex, int toIndex)
    {
        int count = toIndex - fromIndex + 1;
        var result = new Token[count];
        for (int i = 0; i < count; i++)
            result[i] = tokens[fromIndex + i];

        return result;
    }

    private static string JoinTokens(Token[] tokens)
    {
        if (tokens.Length == 1)
            return tokens[0].Text;

        var builder = new StringBuilder();
        for (int i = 0; i < tokens.Length; i++)
            builder.Append(tokens[i].Text);

        return builder.ToString();
    }

    private static bool IsBoundaryToken(Token token) =>
        token.Kind is not TokenKind.Word and not TokenKind.Number &&
        token.Text is not ("'" or "’" or "ʼ");

    private static bool HasCyrillicContext(IReadOnlyList<Token> tokens)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].HasTrait(TokenTraits.ContainsCyrillic))
                return true;
        }

        return false;
    }

    private static bool IsEntirelyLatinLayout(string text)
    {
        bool hasLatinLetters = false;
        foreach (char c in text)
        {
            if (char.IsLetter(c))
            {
                if (IsLatin(c))
                    hasLatinLetters = true;
                else
                    return false;
            }
        }

        return hasLatinLetters;
    }

    private static bool HasMixedScripts(string text)
    {
        bool hasCyrillic = false;
        bool hasLatin = false;

        foreach (char c in text)
        {
            if (IsCyrillic(c))
                hasCyrillic = true;
            else if (IsLatin(c))
                hasLatin = true;

            if (hasCyrillic && hasLatin)
                return true;
        }

        return false;
    }

    private static string MatchCapitalization(string suggestion, string original)
    {
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        bool hasLetters = false;
        bool allUpper = true;
        foreach (char c in original)
        {
            if (!char.IsLetter(c))
                continue;

            hasLetters = true;
            if (!char.IsUpper(c))
            {
                allUpper = false;
                break;
            }
        }

        if (hasLetters && allUpper)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        if (char.IsLetter(original[0]) && char.IsUpper(original[0]))
            return char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..];

        return suggestion;
    }

    private static bool IsCyrillic(char c) =>
        c is (>= '\u0400' and <= '\u04FF') or (>= '\u0500' and <= '\u052F');

    private static bool IsLatin(char c) =>
        c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');
}
