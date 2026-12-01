using System.Collections.Frozen;
using System.Text;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Lexicon;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Spelling.Candidates;
using Pero.Engine.Spelling.SymSpell;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Artifacts;

/// <summary>
/// Pre-spelling detector for wrong keyboard layout (EN->UK, 2-char EN preps, partial mid-word layout,
/// chained Layout+1-edit), Russian layout intrusions with sentence-level RU-prose guard, mixed Cyrillic/Latin
/// homoglyphs, OCR &amp; mobile top-row digits (ordinal/unit-protected), Shift-layer digit/punct slips,
/// JCUKEN punctuation-as-letter, lookalike apostrophes, stray symbol intrusions, Latynka transliteration,
/// and spaced-out words.
/// </summary>
public sealed class OcrAndLayoutArtifactAnalyzer : BaseSentenceAnalyzer
{
    private const int MaxRuBeamCandidates = 32;
    private const int MaxLatynkaBeamCandidates = 128;

    private static readonly FrozenSet<string> _ukrainianOrdinalAndUnitSuffixes =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "го", "ого", "му", "ому", "ми", "й", "ий", "ій", "им", "ім", "ою", "я", "ю", "ї", "м", "х", "а", "е", "є",
            "грн", "коп", "см", "мм", "дм", "км", "кг", "мг", "г", "т", "л", "мл", "с", "сек", "хв", "год",
            "р", "рр", "ст", "шт", "тис", "млн", "млрд", "га", "кв", "квт", "вт", "гц", "мгц", "ггц", "кб", "мб", "гб", "тб"
        }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    private static readonly (string Latin, string[] Ukrainian)[] _latynkaDigraphs =
    [
        ("shch", ["щ"]),
        ("zgh", ["зг"]),
        ("zh", ["ж", "зг"]),
        ("kh", ["х", "кг"]),
        ("ts", ["ц", "тс"]),
        ("ch", ["ч", "цг"]),
        ("sh", ["ш", "сг"]),
        ("iu", ["ю", "іу"]),
        ("yu", ["ю"]),
        ("ia", ["я", "іа"]),
        ("ya", ["я"]),
        ("ie", ["є", "іе"]),
        ("ye", ["є"]),
        ("yi", ["ї", "иі", "йі"])
    ];

    private readonly CompositeLexicon<UkMorphologyTag> _lexicon;
    private readonly ArtifactsProfile _profile;
    private readonly VirtualSymSpellEngine<UkMorphologyTag>? _symSpell;
    private readonly NgramLanguageModel _ngramModel;

    public OcrAndLayoutArtifactAnalyzer(
        CompositeLexicon<UkMorphologyTag> lexicon,
        ArtifactsProfile profile,
        VirtualSymSpellEngine<UkMorphologyTag>? symSpell = null,
        NgramLanguageModel? ngramModel = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);
        ArgumentNullException.ThrowIfNull(profile);

        _lexicon = lexicon;
        _profile = profile;
        _symSpell = symSpell;
        _ngramModel = ngramModel ?? NgramLanguageModel.Empty(LanguageCode.UkUa);
    }

    public override string Name => "OcrAndLayoutArtifacts";
    public override AnalyzerPhase Phase => AnalyzerPhase.PreSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactWrongLayoutId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactRussianLayoutId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactHomoglyphId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactOcrDigitId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactStraySymbolId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactSpacedWordId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.ArtifactTransliterationId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        IReadOnlyList<Token> tokens = sentence.Tokens;
        SentenceScriptContext scriptCtx = InspectSentenceScript(tokens);
        int skipUntilIndex = -1;

        for (int i = 0; i < tokens.Count; i++)
        {
            if (i <= skipUntilIndex)
                continue;

            if (collector.IsSpanClaimed(tokens[i].Span))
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

            CheckChunkRange(tokens, i, endIndex, in scriptCtx, context, collector);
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
        string lowerCandidate = UkrainianWordNormalizer.NormalizeForLexicon(candidate.ToLower(UkrainianLexer.UkCulture));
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
        in SentenceScriptContext scriptCtx,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        if (TryHandleShiftPunctOnNumber(tokens, startIndex, endIndex, collector))
            return;

        if (TryHandleEnPunctAfterCyrillicWord(tokens, startIndex, endIndex, collector))
            return;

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

        if (originalText.Length >= 2)
        {
            string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(originalText.ToLower(UkrainianLexer.UkCulture));
            if (_lexicon.IsKnownWord(lookupForm.AsSpan(), context.UserLexicon, context.Profile.SessionIgnoredWords))
                return;
        }

        var span = TextSpan.FromBounds(coreTokens[0].Span.Start, coreTokens[^1].Span.End);
        (ulong prevHash, ulong nextHash) = ResolveContextNeighborHashes(tokens, coreStart, coreEnd);

        if (TryHandleShiftDigitAfterCyrillicWord(coreTokens, span, collector))
            return;

        if (originalText.Length >= 2 &&
            TryHandleWrongLayout(coreTokens, originalText, span, in scriptCtx, collector))
        {
            return;
        }

        if ((coreStart > startIndex || coreEnd < endIndex) &&
            !_profile.LatinExclusionWords.Contains(originalText) &&
            TryHandleExpandedLayout(tokens, startIndex, endIndex, coreStart, coreEnd, in scriptCtx, context, collector))
        {
            return;
        }

        if (originalText.Length < 2)
            return;

        if (!scriptCtx.IsRussianProseSentence &&
            TryHandleRussianLayoutIntrusion(coreTokens, originalText, span, prevHash, nextHash, collector))
        {
            return;
        }

        if (TryHandleHomoglyphsOrPartialLayout(coreTokens, originalText, span, collector))
            return;

        if (TryHandleOcrOrMobileDigits(coreTokens, originalText, span, collector))
            return;

        if (TryHandlePunctAsLetterOrStrayIntrusion(coreTokens, originalText, span, prevHash, nextHash, collector))
            return;

        if (scriptCtx.CyrillicWordCount >= 2)
            TryHandleLatynkaTransliteration(coreTokens, originalText, span, prevHash, nextHash, collector);
    }

    private bool TryHandleShiftPunctOnNumber(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        IDiagnosticCollector collector)
    {
        if (endIndex - startIndex != 1)
            return false;

        Token first = tokens[startIndex];
        Token second = tokens[endIndex];
        if (first.Kind is not TokenKind.Punctuation and not TokenKind.Symbol ||
            second.Kind != TokenKind.Number ||
            first.Text.Length != 1)
        {
            return false;
        }

        if (!_profile.ShiftPunctToDigitMap.TryGetValue(first.Text[0], out char digit))
            return false;

        Token[] chunk = [first, second];
        var span = TextSpan.FromBounds(first.Span.Start, second.Span.End);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactOcrDigitId, $"{digit}{second.Text}", confidence: 0.88f);
        collector.ClaimSpan(span);
        return true;
    }

    private bool TryHandleEnPunctAfterCyrillicWord(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        IDiagnosticCollector collector)
    {
        if (endIndex - startIndex != 1)
            return false;

        Token first = tokens[startIndex];
        Token second = tokens[endIndex];
        if (first.Kind != TokenKind.Word ||
            !first.HasTrait(TokenTraits.ContainsCyrillic) ||
            second.Kind is not TokenKind.Symbol and not TokenKind.Punctuation ||
            second.Text.Length != 1)
        {
            return false;
        }

        string? ukPunct = second.Text[0] switch
        {
            '&' => "?",
            '^' => ":",
            '$' => ";",
            _ => null
        };

        if (ukPunct is null)
            return false;

        Token[] chunk = [first, second];
        var span = TextSpan.FromBounds(first.Span.Start, second.Span.End);
        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, $"{first.Text}{ukPunct}", confidence: 0.90f);
        collector.ClaimSpan(span);
        return true;
    }

    private bool TryHandleShiftDigitAfterCyrillicWord(
        Token[] chunk,
        TextSpan span,
        IDiagnosticCollector collector)
    {
        if (chunk.Length != 2 ||
            chunk[0].Kind != TokenKind.Word ||
            !chunk[0].HasTrait(TokenTraits.ContainsCyrillic) ||
            chunk[0].Text.Length < 2 ||
            chunk[1].Kind != TokenKind.Number ||
            chunk[1].Text.Length != 1)
        {
            return false;
        }

        if (!_profile.ShiftDigitToPunctMap.TryGetValue(chunk[1].Text[0], out char punct))
            return false;

        string wordLookup = UkrainianWordNormalizer.NormalizeForLexicon(chunk[0].NormalizedText);
        if (!_lexicon.Contains(wordLookup.AsSpan()))
            return false;

        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, $"{chunk[0].Text}{punct}", confidence: 0.88f);
        collector.ClaimSpan(span);
        return true;
    }

    private bool TryHandleExpandedLayout(
        IReadOnlyList<Token> tokens,
        int startIndex,
        int endIndex,
        int coreStart,
        int coreEnd,
        in SentenceScriptContext scriptCtx,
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
            TryMatchLayoutRange(tokens, leftLimit, coreEnd, in scriptCtx, context, collector))
        {
            return true;
        }

        if (rightLimit > coreEnd &&
            TryMatchLayoutRange(tokens, coreStart, rightLimit, in scriptCtx, context, collector))
        {
            return true;
        }

        if (leftLimit < coreStart && rightLimit > coreEnd &&
            TryMatchLayoutRange(tokens, leftLimit, rightLimit, in scriptCtx, context, collector))
        {
            return true;
        }

        return false;
    }

    private bool TryMatchLayoutRange(
        IReadOnlyList<Token> tokens,
        int fromIndex,
        int toIndex,
        in SentenceScriptContext scriptCtx,
        IAnalysisContext context,
        IDiagnosticCollector collector)
    {
        Token[] expandedTokens = SliceRange(tokens, fromIndex, toIndex);
        string expandedText = JoinTokens(expandedTokens);

        if (expandedText.Length < 2)
            return false;

        string lookupForm = UkrainianWordNormalizer.NormalizeForLexicon(expandedText.ToLower(UkrainianLexer.UkCulture));
        if (_lexicon.IsKnownWord(lookupForm.AsSpan(), context.UserLexicon, context.Profile.SessionIgnoredWords))
            return false;

        var span = TextSpan.FromBounds(expandedTokens[0].Span.Start, expandedTokens[^1].Span.End);
        return TryHandleWrongLayout(expandedTokens, expandedText, span, in scriptCtx, collector);
    }

    private bool TryHandleWrongLayout(
        Token[] chunk,
        string originalText,
        TextSpan span,
        in SentenceScriptContext scriptCtx,
        IDiagnosticCollector collector)
    {
        if (!IsEntirelyLatinLayout(originalText) || _profile.LatinExclusionWords.Contains(originalText))
            return false;

        string mapped = MapLayout(originalText);
        string mappedLower = UkrainianWordNormalizer.NormalizeForLexicon(mapped.ToLower(UkrainianLexer.UkCulture));

        if (originalText.Length == 2 &&
            scriptCtx.CyrillicWordCount >= 2 &&
            _profile.TwoLetterLayoutTargets.Contains(mappedLower))
        {
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, MatchCapitalization(mappedLower, originalText), confidence: 0.92f);
            collector.ClaimSpan(span);
            return true;
        }

        bool meetsLength = originalText.Length >= _profile.MinUnconditionalLayoutLength ||
                           (originalText.Length >= _profile.MinContextualLayoutLength && scriptCtx.HasCyrillic);

        if (!meetsLength)
            return false;

        if (_lexicon.Contains(mappedLower.AsSpan()))
        {
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, mapped, confidence: 0.95f);
            collector.ClaimSpan(span);
            return true;
        }

        if (_symSpell is not null &&
            scriptCtx.HasCyrillic &&
            originalText.Length >= 5 &&
            !UkrainianWordNormalizer.ContainsNonUkrainianChars(mappedLower.AsSpan()))
        {
            IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> fixes = _symSpell.GetCandidates(mappedLower);
            if (fixes.Count > 0 && fixes[0].EditDistance <= 0.45f && fixes[0].Frequency >= 12)
            {
                string suggestion = MatchCapitalization(fixes[0].Word, originalText);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, suggestion, confidence: 0.88f);
                collector.ClaimSpan(span);
                return true;
            }
        }

        return false;
    }

    private bool TryHandleRussianLayoutIntrusion(
        Token[] chunk,
        string originalText,
        TextSpan span,
        ulong prevHash,
        ulong nextHash,
        IDiagnosticCollector collector)
    {
        if (_profile.RuToUkMap.Count == 0)
            return false;

        string lowered = UkrainianWordNormalizer.NormalizeForLexicon(originalText.ToLower(UkrainianLexer.UkCulture));
        bool hasRuChar = false;
        for (int i = 0; i < lowered.Length; i++)
        {
            if (_profile.RuToUkMap.ContainsKey(lowered[i]))
            {
                hasRuChar = true;
                break;
            }
        }

        if (!hasRuChar)
            return false;

        var beams = new List<string>(8) { string.Empty };
        for (int i = 0; i < lowered.Length; i++)
        {
            char c = lowered[i];
            if (_profile.RuToUkMap.TryGetValue(c, out string[]? replacements))
            {
                beams = ExpandBeams(beams, replacements, MaxRuBeamCandidates);
            }
            else
            {
                for (int b = 0; b < beams.Count; b++)
                    beams[b] += c;
            }
        }

        string? bestExact = SelectBestLexiconCandidate(beams, prevHash, nextHash);
        if (bestExact is not null)
        {
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactRussianLayoutId, MatchCapitalization(bestExact, originalText), confidence: 0.94f);
            collector.ClaimSpan(span);
            return true;
        }

        if (_symSpell is not null && beams.Count > 0)
        {
            for (int b = 0; b < Math.Min(beams.Count, 3); b++)
            {
                IReadOnlyList<CorrectionCandidate<UkMorphologyTag>> fixes = _symSpell.GetCandidates(beams[b]);
                if (fixes.Count > 0 && fixes[0].EditDistance <= 0.65f)
                {
                    ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactRussianLayoutId, MatchCapitalization(fixes[0].Word, originalText), confidence: 0.86f);
                    collector.ClaimSpan(span);
                    return true;
                }
            }
        }

        return false;
    }

    private bool TryHandleHomoglyphsOrPartialLayout(
        Token[] chunk,
        string originalText,
        TextSpan span,
        IDiagnosticCollector collector)
    {
        if (!HasMixedScripts(originalText))
            return false;

        if (TryMapHomoglyphs(originalText, out string mapped))
        {
            string mappedLower = UkrainianWordNormalizer.NormalizeForLexicon(mapped.ToLower(UkrainianLexer.UkCulture));
            if (_lexicon.Contains(mappedLower.AsSpan()))
            {
                string suggestion = MatchCapitalization(mapped, originalText);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactHomoglyphId, suggestion, confidence: 0.95f);
                collector.ClaimSpan(span);
                return true;
            }
        }

        string partialMapped = MapLayout(originalText);
        string partialLower = UkrainianWordNormalizer.NormalizeForLexicon(partialMapped.ToLower(UkrainianLexer.UkCulture));
        if (_lexicon.Contains(partialLower.AsSpan()))
        {
            string suggestion = MatchCapitalization(partialLower, originalText);
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactWrongLayoutId, suggestion, confidence: 0.92f);
            collector.ClaimSpan(span);
            return true;
        }

        return false;
    }

    private bool TryHandleOcrOrMobileDigits(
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

        if (chunk.Length == 2 &&
            chunk[0].Kind == TokenKind.Number &&
            chunk[1].Kind == TokenKind.Word)
        {
            if (!chunk[1].HasTrait(TokenTraits.ContainsCyrillic) ||
                _ukrainianOrdinalAndUnitSuffixes.Contains(chunk[1].NormalizedText))
            {
                return false;
            }
        }

        if (TryMapOcrDigits(originalText, out string mapped))
        {
            string suggestion = MatchCapitalization(mapped, originalText);
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactOcrDigitId, suggestion, confidence: 0.90f);
            collector.ClaimSpan(span);
            return true;
        }

        if (TryMapMobileTopRowDigit(originalText, out string mobileMapped))
        {
            string suggestion = MatchCapitalization(mobileMapped, originalText);
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactOcrDigitId, suggestion, confidence: 0.88f);
            collector.ClaimSpan(span);
            return true;
        }

        return false;
    }

    private bool TryHandlePunctAsLetterOrStrayIntrusion(
        Token[] chunk,
        string originalText,
        TextSpan span,
        ulong prevHash,
        ulong nextHash,
        IDiagnosticCollector collector)
    {
        if (chunk.Length < 3 || chunk[0].Kind != TokenKind.Word || chunk[^1].Kind != TokenKind.Word)
            return false;

        // 1. TYP-E10: Lookalike apostrophe (` / ´ / ") inside word ("м`яч" -> "м'яч", "комп\"ютер" -> "комп'ютер")
        if (chunk.Length == 3 && chunk[1].Text is "`" or "´" or "\"")
        {
            string withApostrophe = $"{chunk[0].NormalizedText}'{chunk[2].NormalizedText}";
            if (_lexicon.Contains(UkrainianWordNormalizer.NormalizeForLexicon(withApostrophe).AsSpan()))
            {
                string suggestion = MatchCapitalization(withApostrophe, originalText);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactStraySymbolId, suggestion, confidence: 0.94f);
                collector.ClaimSpan(span);
                return true;
            }
        }

        // 2. Compare JCUKEN punct-as-letter (",->б", ".->ю", ";->ж", "'->є", "[->х", "]->ї") vs MissingSpaceAfter
        if (chunk.Length == 3 && chunk[1].Text.Length == 1)
        {
            char punctChar = chunk[1].Text[0];
            string leftNorm = UkrainianWordNormalizer.NormalizeForLexicon(chunk[0].NormalizedText);
            string rightNorm = UkrainianWordNormalizer.NormalizeForLexicon(chunk[2].NormalizedText);

            bool leftKnown = _lexicon.TryGetFrequencyAndTags(leftNorm.AsSpan(), out byte leftFreq, out UkMorphologyTag[] leftTags);
            bool rightKnown = _lexicon.TryGetFrequencyAndTags(rightNorm.AsSpan(), out byte rightFreq, out _);

            if (_profile.JcukenPunctToCharMap.TryGetValue(punctChar, out char jcukenChar))
            {
                string replaced = string.Concat(leftNorm, jcukenChar.ToString(), rightNorm);
                if (_lexicon.TryGetFrequencyAndTags(replaced.AsSpan(), out byte mergedFreq, out UkMorphologyTag[] mergedTags) &&
                    ComputeLexicalPenalty(mergedTags) < 200)
                {
                    bool deferToMissingSpace = leftKnown && rightKnown &&
                        ShouldDeferJcukenToPunctuationSpacing(
                            leftNorm, rightNorm, punctChar, leftFreq, rightFreq, leftTags,
                            replaced, mergedFreq, prevHash, nextHash);

                    if (!deferToMissingSpace)
                    {
                        string suggestion = MatchCapitalization(replaced, originalText);
                        ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactStraySymbolId, suggestion, confidence: 0.92f);
                        collector.ClaimSpan(span);
                        return true;
                    }

                    return false;
                }
            }

            // No JCUKEN word formed: preserve normal MissingSpaceAfter behavior ("Привіт,світ.", "за,раз", "про,те")
            if (punctChar is ',' or '.' or ';' or ':' &&
                leftKnown &&
                rightKnown &&
                ((chunk[0].Text.Length >= 3 && chunk[2].Text.Length >= 3) ||
                 (leftFreq >= 8 && rightFreq >= 8)))
            {
                return false;
            }
        }

        // 3. TYP-E07 / TYP-J03: Delete stray mid-word symbol ("при@віт" -> "привіт", "прив≤т" -> "привіт")
        var sb = new StringBuilder(originalText.Length);
        for (int i = 0; i < chunk.Length; i++)
        {
            if (chunk[i].Kind == TokenKind.Word)
                sb.Append(chunk[i].Text);
        }

        string cleaned = sb.ToString();
        if (cleaned.Length > 2 && cleaned.Length < originalText.Length)
        {
            string normalizedClean = UkrainianWordNormalizer.NormalizeForLexicon(cleaned.ToLower(UkrainianLexer.UkCulture));
            if (_lexicon.Contains(normalizedClean.AsSpan()))
            {
                string suggestion = MatchCapitalization(cleaned, originalText);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactStraySymbolId, suggestion, confidence: 0.88f);
                collector.ClaimSpan(span);
                return true;
            }
        }

        // 4. TYP-E06 / TYP-H17: Context-ranked single-position alphabet substitution ("прив,т" -> "привіт" over "приват")
        if (chunk.Length == 3 &&
            chunk[1].Text.Length == 1 &&
            chunk[0].HasTrait(TokenTraits.ContainsCyrillic) &&
            chunk[2].HasTrait(TokenTraits.ContainsCyrillic) &&
            _symSpell is not null)
        {
            string left = UkrainianWordNormalizer.NormalizeForLexicon(chunk[0].NormalizedText);
            string right = UkrainianWordNormalizer.NormalizeForLexicon(chunk[2].NormalizedText);
            IReadOnlyList<char> alphabet = _symSpell.PenaltyMatrix.Alphabet;
            Span<char> probe = stackalloc char[left.Length + 1 + right.Length];
            left.AsSpan().CopyTo(probe);
            right.AsSpan().CopyTo(probe[(left.Length + 1)..]);

            var hits = new List<string>(4);
            for (int a = 0; a < alphabet.Count; a++)
            {
                probe[left.Length] = alphabet[a];
                if (_lexicon.Contains(probe))
                    hits.Add(probe.ToString());
            }

            string? bestHit = SelectBestLexiconCandidate(hits, prevHash, nextHash);
            if (bestHit is not null)
            {
                string suggestion = MatchCapitalization(bestHit, originalText);
                ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactStraySymbolId, suggestion, confidence: 0.88f);
                collector.ClaimSpan(span);
                return true;
            }
        }

        return false;
    }

    private bool ShouldDeferJcukenToPunctuationSpacing(
        string leftNorm,
        string rightNorm,
        char punctChar,
        byte leftFreq,
        byte rightFreq,
        UkMorphologyTag[] leftTags,
        string mergedWord,
        byte mergedFreq,
        ulong prevHash,
        ulong nextHash)
    {
        if (punctChar is not (',' or '.' or ';' or ':'))
            return false;

        int mergedScore = mergedFreq * 4;
        if (!_ngramModel.IsEmpty)
        {
            ulong mHash = MurmurHash3.Hash(mergedWord);
            if (prevHash != 0UL)
                mergedScore += _ngramModel.GetBigramScore(prevHash, mHash) * 5;
            if (nextHash != 0UL)
                mergedScore += _ngramModel.GetBigramScore(mHash, nextHash) * 5;
        }

        int splitScore = Math.Min(leftFreq, rightFreq) * 3;
        if (!_ngramModel.IsEmpty)
        {
            ulong lHash = MurmurHash3.Hash(leftNorm);
            ulong rHash = MurmurHash3.Hash(rightNorm);
            if (prevHash != 0UL)
                splitScore += _ngramModel.GetBigramScore(prevHash, lHash) * 2;
            if (nextHash != 0UL)
                splitScore += _ngramModel.GetBigramScore(rHash, nextHash) * 2;
        }

        // Prepositions ("від", "без", "для", "про") never take a comma before a word; ';' inside lowercase chunks strongly favors 'ж'
        if (punctChar == ';')
            splitScore -= 50;
        if (IsStrictlyPreposition(leftTags))
            splitScore -= 80;
        if (leftFreq < 6 || rightFreq < 6)
            splitScore -= 40;

        return splitScore > mergedScore;
    }

    private static bool IsStrictlyPreposition(UkMorphologyTag[] tags)
    {
        if (tags.Length == 0)
            return false;

        for (int i = 0; i < tags.Length; i++)
        {
            if (tags[i].PartOfSpeech != PartOfSpeech.Preposition)
                return false;
        }

        return true;
    }

    private void TryHandleLatynkaTransliteration(
        Token[] chunk,
        string originalText,
        TextSpan span,
        ulong prevHash,
        ulong nextHash,
        IDiagnosticCollector collector)
    {
        if (originalText.Length < 4 ||
            originalText.Length > 28 ||
            !IsEntirelyLatinLetters(originalText) ||
            _profile.LatinExclusionWords.Contains(originalText))
        {
            return;
        }

        string lower = originalText.ToLowerInvariant();
        var beams = new List<string>(16) { string.Empty };
        int pos = 0;

        while (pos < lower.Length)
        {
            bool matchedDigraph = false;
            for (int d = 0; d < _latynkaDigraphs.Length; d++)
            {
                (string lat, string[] ukOptions) = _latynkaDigraphs[d];
                if (lower.AsSpan(pos).StartsWith(lat.AsSpan(), StringComparison.Ordinal))
                {
                    beams = ExpandBeams(beams, ukOptions, MaxLatynkaBeamCandidates);
                    pos += lat.Length;
                    matchedDigraph = true;
                    break;
                }
            }

            if (matchedDigraph)
                continue;

            string[]? singleOptions = MapLatynkaChar(lower[pos]);
            if (singleOptions is null)
                return;

            beams = ExpandBeams(beams, singleOptions, MaxLatynkaBeamCandidates);
            pos++;
        }

        string? best = SelectBestLexiconCandidate(beams, prevHash, nextHash);
        if (best is not null)
        {
            string suggestion = MatchCapitalization(best, originalText);
            ReportReplacement(collector, chunk, UkrainianRuleCatalog.ArtifactTransliterationId, suggestion, confidence: 0.88f);
            collector.ClaimSpan(span);
        }
    }

    private string? SelectBestLexiconCandidate(List<string> candidates, ulong prevHash, ulong nextHash)
    {
        string? bestWord = null;
        int bestScore = int.MinValue;

        for (int i = 0; i < candidates.Count; i++)
        {
            string cand = candidates[i];
            if (!_lexicon.TryGetFrequencyAndTags(cand.AsSpan(), out byte freq, out UkMorphologyTag[] tags))
                continue;

            int penalty = ComputeLexicalPenalty(tags);
            int ngramBonus = 0;

            if (!_ngramModel.IsEmpty)
            {
                ulong candHash = MurmurHash3.Hash(cand);
                if (prevHash != 0UL)
                    ngramBonus += _ngramModel.GetBigramScore(prevHash, candHash) * 4;
                if (nextHash != 0UL)
                    ngramBonus += _ngramModel.GetBigramScore(candHash, nextHash) * 4;
                if (prevHash != 0UL && nextHash != 0UL)
                    ngramBonus += _ngramModel.GetTrigramScore(prevHash, candHash, nextHash) * 6;
            }

            int score = ngramBonus + (freq * 3) - penalty;
            if (bestWord is null || score > bestScore)
            {
                bestScore = score;
                bestWord = cand;
            }
        }

        return bestWord;
    }

    private static int ComputeLexicalPenalty(UkMorphologyTag[] tags)
    {
        if (tags.Length == 0)
            return 0;

        int minPenalty = int.MaxValue;
        for (int i = 0; i < tags.Length; i++)
        {
            GrammarFeatures f = tags[i].Features;
            int p = (f & (GrammarFeatures.Bad | GrammarFeatures.Vulgar | GrammarFeatures.Obscene)) != 0
                ? 250
                : (f & (GrammarFeatures.Archaic | GrammarFeatures.Substandard | GrammarFeatures.Slang)) != 0
                    ? 80
                    : (f & (GrammarFeatures.Rare | GrammarFeatures.Alternative)) != 0
                        ? 30
                        : 0;

            if (p < minPenalty)
                minPenalty = p;
        }

        return minPenalty == int.MaxValue ? 0 : minPenalty;
    }

    private static (ulong PrevHash, ulong NextHash) ResolveContextNeighborHashes(
        IReadOnlyList<Token> tokens,
        int coreStart,
        int coreEnd)
    {
        ulong prevHash = 0UL;
        for (int i = coreStart - 1; i >= 0; i--)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            if (tokens[i].Kind == TokenKind.Word)
                prevHash = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(tokens[i].NormalizedText));
            break;
        }

        ulong nextHash = 0UL;
        for (int i = coreEnd + 1; i < tokens.Count; i++)
        {
            if (tokens[i].IsWhitespaceOrNewLine)
                continue;

            if (tokens[i].Kind == TokenKind.Word)
                nextHash = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(tokens[i].NormalizedText));
            break;
        }

        return (prevHash, nextHash);
    }

    private bool TryMapMobileTopRowDigit(string text, out string result)
    {
        result = string.Empty;
        if (_profile.MobileTopRowDigitMap.Count == 0 || text.Length < 4)
            return false;

        int digitIdx = -1;
        int digitCount = 0;
        bool hasCyrillic = false;

        for (int i = 0; i < text.Length; i++)
        {
            if (char.IsDigit(text[i]))
            {
                digitIdx = i;
                digitCount++;
            }
            else if (IsCyrillic(text[i]))
            {
                hasCyrillic = true;
            }
        }

        if (!hasCyrillic || digitCount != 1 || digitIdx <= 0)
            return false;

        if (!_profile.MobileTopRowDigitMap.TryGetValue(text[digitIdx], out char[]? replacements))
            return false;

        string lower = text.ToLower(UkrainianLexer.UkCulture);
        Span<char> buffer = stackalloc char[lower.Length];
        lower.AsSpan().CopyTo(buffer);

        for (int r = 0; r < replacements.Length; r++)
        {
            buffer[digitIdx] = replacements[r];
            if (_lexicon.Contains(buffer))
            {
                result = buffer.ToString();
                return true;
            }
        }

        return false;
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
            string lookup = UkrainianWordNormalizer.NormalizeForLexicon(candidate.ToLower(UkrainianLexer.UkCulture));
            if (_lexicon.Contains(lookup.AsSpan()))
            {
                result = candidate;
                return true;
            }

            return false;
        }

        for (int i = 0; i < _profile.AmbiguousOneReplacements.Count; i++)
        {
            string replaced = candidate.Replace('1', _profile.AmbiguousOneReplacements[i]);
            string lookup = UkrainianWordNormalizer.NormalizeForLexicon(replaced.ToLower(UkrainianLexer.UkCulture));
            if (_lexicon.Contains(lookup.AsSpan()))
            {
                result = replaced;
                return true;
            }
        }

        return false;
    }

    private SentenceScriptContext InspectSentenceScript(IReadOnlyList<Token> tokens)
    {
        int cyrillicWords = 0;
        int totalWords = 0;
        int russianSignalWords = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            totalWords++;
            if (tok.HasTrait(TokenTraits.ContainsCyrillic))
                cyrillicWords++;

            if (tok.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
                _profile.RuSentenceGuardWords.Contains(tok.NormalizedText))
            {
                russianSignalWords++;
            }
        }

        bool isRussianProse = (russianSignalWords >= 3 && (russianSignalWords * 2) >= totalWords) ||
                              (russianSignalWords >= 2 && totalWords <= 4);
        return new SentenceScriptContext(cyrillicWords > 0, cyrillicWords, isRussianProse);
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

    private static List<string> ExpandBeams(List<string> beams, string[] options, int maxBeams)
    {
        var next = new List<string>(Math.Min(maxBeams, beams.Count * options.Length));
        for (int b = 0; b < beams.Count && next.Count < maxBeams; b++)
        {
            for (int o = 0; o < options.Length && next.Count < maxBeams; o++)
                next.Add(beams[b] + options[o]);
        }

        return next;
    }

    private static string[]? MapLatynkaChar(char c) => c switch
    {
        'a' => ["а"],
        'b' => ["б"],
        'v' => ["в"],
        'g' => ["г", "ґ"],
        'h' => ["г", "х"],
        'd' => ["д"],
        'e' => ["е", "є"],
        'z' => ["з"],
        'i' => ["і", "и"],
        'y' => ["и", "й"],
        'j' => ["й"],
        'k' => ["к"],
        'l' => ["л"],
        'm' => ["м"],
        'n' => ["н"],
        'o' => ["о"],
        'p' => ["п"],
        'r' => ["р"],
        's' => ["с"],
        't' => ["т"],
        'u' => ["у"],
        'f' => ["ф"],
        'c' => ["ц", "к"],
        _ => null
    };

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

    private static bool IsEntirelyLatinLetters(string text)
    {
        foreach (char c in text)
        {
            if (!IsLatin(c))
                return false;
        }

        return text.Length > 0;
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

    private readonly record struct SentenceScriptContext(
        bool HasCyrillic,
        int CyrillicWordCount,
        bool IsRussianProseSentence);
}
