using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;

namespace Pero.Languages.Uk_UA;

/// <summary>
/// Single authoritative catalog of all 55 Ukrainian rule identifiers, categories, default severities,
/// scopes, and sweep-line arbitration priorities.
/// </summary>
public static class UkrainianRuleCatalog
{
    public static readonly RuleId SpellingErrorId = new("UK_UA_SPELLING_ERROR");
    public static readonly RuleId SpellingUnknownWordId = new("UK_UA_SPELLING_UNKNOWN_WORD");
    public static readonly RuleId SpellingRealWordId = new("UK_UA_SPELLING_REAL_WORD");

    public static readonly RuleId ArtifactMojibakeId = new("UK_UA_ARTIFACT_MOJIBAKE");
    public static readonly RuleId ArtifactHtmlEntityId = new("UK_UA_ARTIFACT_HTML_ENTITY");
    public static readonly RuleId ArtifactWrongLayoutId = new("UK_UA_ARTIFACT_WRONG_LAYOUT");
    public static readonly RuleId ArtifactRussianLayoutId = new("UK_UA_ARTIFACT_RUSSIAN_LAYOUT");
    public static readonly RuleId ArtifactHomoglyphId = new("UK_UA_ARTIFACT_HOMOGLYPH");
    public static readonly RuleId ArtifactOcrDigitId = new("UK_UA_ARTIFACT_OCR_DIGIT");
    public static readonly RuleId ArtifactStraySymbolId = new("UK_UA_ARTIFACT_STRAY_SYMBOL");
    public static readonly RuleId ArtifactSpacedWordId = new("UK_UA_ARTIFACT_SPACED_WORD");
    public static readonly RuleId ArtifactTransliterationId = new("UK_UA_ARTIFACT_TRANSLITERATION");

    public static readonly RuleId SpacingPdfHyphenationId = new("UK_UA_SPACING_PDF_HYPHENATION");
    public static readonly RuleId SpacingCamelCaseId = new("UK_UA_SPACING_CAMEL_CASE");
    public static readonly RuleId SpacingGluedWordsId = new("UK_UA_SPACING_GLUED_WORDS");
    public static readonly RuleId SpacingShiftedBoundaryId = new("UK_UA_SPACING_SHIFTED_BOUNDARY");
    public static readonly RuleId SpacingSplitWordId = new("UK_UA_SPACING_SPLIT_WORD");
    public static readonly RuleId SpacingStutterFragmentId = new("UK_UA_SPACING_STUTTER_FRAGMENT");
    public static readonly RuleId SpacingMultipleSpacesId = new("UK_UA_SPACING_MULTIPLE_SPACES");
    public static readonly RuleId SpacingTrailingWhitespaceId = new("UK_UA_SPACING_TRAILING_WHITESPACE");

    public static readonly RuleId DuplicationPhraseId = new("UK_UA_DUPLICATION_PHRASE");
    public static readonly RuleId DuplicationWordId = new("UK_UA_DUPLICATION_WORD");

    public static readonly RuleId GrammarPrepositionCaseId = new("UK_UA_GRAMMAR_PREPOSITION_CASE");
    public static readonly RuleId GrammarAdjNounAgreementId = new("UK_UA_GRAMMAR_ADJ_NOUN_AGREEMENT");
    public static readonly RuleId GrammarNumeralAgreementId = new("UK_UA_GRAMMAR_NUMERAL_AGREEMENT");
    public static readonly RuleId GrammarSubjectVerbAgreementId = new("UK_UA_GRAMMAR_SUBJECT_VERB_AGREEMENT");
    public static readonly RuleId GrammarInfinitiveGovernmentId = new("UK_UA_GRAMMAR_INFINITIVE_GOVERNMENT");

    public static readonly RuleId StructuralUnmatchedOpenId = new("UK_UA_STRUCTURAL_UNMATCHED_OPEN");
    public static readonly RuleId StructuralUnmatchedCloseId = new("UK_UA_STRUCTURAL_UNMATCHED_CLOSE");
    public static readonly RuleId StructuralUnpairedQuoteId = new("UK_UA_STRUCTURAL_UNPAIRED_QUOTE");

    public static readonly RuleId PunctSpaceBeforeId = new("UK_UA_PUNCT_SPACE_BEFORE");
    public static readonly RuleId PunctMissingSpaceAfterId = new("UK_UA_PUNCT_MISSING_SPACE_AFTER");
    public static readonly RuleId PunctDoubleId = new("UK_UA_PUNCT_DOUBLE");
    public static readonly RuleId PunctMalformedEllipsisId = new("UK_UA_PUNCT_MALFORMED_ELLIPSIS");
    public static readonly RuleId PunctReversedOrMixedQuotesId = new("UK_UA_PUNCT_REVERSED_OR_MIXED_QUOTES");
    public static readonly RuleId PunctExcessiveExclamationId = new("UK_UA_PUNCT_EXCESSIVE_EXCLAMATION");
    public static readonly RuleId PunctExcessiveQuestionId = new("UK_UA_PUNCT_EXCESSIVE_QUESTION");
    public static readonly RuleId PunctSpaceBeforeApostropheId = new("UK_UA_PUNCT_SPACE_BEFORE_APOSTROPHE");
    public static readonly RuleId PunctSpaceAfterApostropheId = new("UK_UA_PUNCT_SPACE_AFTER_APOSTROPHE");
    public static readonly RuleId PunctHyphenForDashId = new("UK_UA_PUNCT_HYPHEN_FOR_DASH");
    public static readonly RuleId PunctDoubleHyphenId = new("UK_UA_PUNCT_DOUBLE_HYPHEN");
    public static readonly RuleId PunctMissingSpaceDashId = new("UK_UA_PUNCT_MISSING_SPACE_DASH");
    public static readonly RuleId PunctSpaceInsideQuotesId = new("UK_UA_PUNCT_SPACE_INSIDE_QUOTES");
    public static readonly RuleId PunctSpaceInsideParenthesesId = new("UK_UA_PUNCT_SPACE_INSIDE_PARENTHESES");
    public static readonly RuleId PunctMissingSpaceBeforeParenthesisId = new("UK_UA_PUNCT_MISSING_SPACE_BEFORE_PARENTHESIS");

    public static readonly RuleId NumMissingSpaceUnitId = new("UK_UA_NUM_MISSING_SPACE_UNIT");
    public static readonly RuleId NumMissingSpacePercentId = new("UK_UA_NUM_MISSING_SPACE_PERCENT");
    public static readonly RuleId NumMissingHyphenEndingId = new("UK_UA_NUM_MISSING_HYPHEN_ENDING");
    public static readonly RuleId NumWrongEndingId = new("UK_UA_NUM_WRONG_ENDING");
    public static readonly RuleId NumSpacedRangeId = new("UK_UA_NUM_SPACED_RANGE");
    public static readonly RuleId NumWrongDashRangeId = new("UK_UA_NUM_WRONG_DASH_RANGE");
    public static readonly RuleId NumRomanCyrillicId = new("UK_UA_NUM_ROMAN_CYRILLIC");

    public static readonly RuleId CaseSentenceStartId = new("UK_UA_CASE_SENTENCE_START");
    public static readonly RuleId CaseMixedId = new("UK_UA_CASE_MIXED");
    public static readonly RuleId CaseInvertedId = new("UK_UA_CASE_INVERTED");

    public static IReadOnlyList<RuleDescriptor> AllRules { get; } =
    [
        // Tier 1A: Encoding & Markup Corruption (96-99)
        new(ArtifactMojibakeId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 97),
        new(ArtifactHtmlEntityId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 96),

        // Tier 1B: High-Confidence Artifacts & Layout (80-95)
        new(ArtifactWrongLayoutId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 95),
        new(ArtifactRussianLayoutId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 93),
        new(ArtifactHomoglyphId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 92),
        new(ArtifactOcrDigitId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 90),
        new(SpacingPdfHyphenationId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 88),
        new(ArtifactSpacedWordId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 85),
        new(ArtifactTransliterationId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 84),
        new(ArtifactStraySymbolId, DiagnosticCategory.Artifact, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 82),

        // Tier 2: Word Boundaries & Compounds (70-79)
        new(SpacingCamelCaseId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 78),
        new(SpacingGluedWordsId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 76),
        new(SpacingShiftedBoundaryId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 75),
        new(SpacingSplitWordId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 74),
        new(SpacingStutterFragmentId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 73),

        // Tier 3: Grammar, Duplication, Real-Word & Script-Specific Numerals (50-69)
        new(DuplicationPhraseId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 65),
        new(DuplicationWordId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 62),
        new(GrammarPrepositionCaseId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 60),
        new(GrammarAdjNounAgreementId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 59),
        new(NumWrongEndingId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 58),
        new(GrammarNumeralAgreementId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 57),
        new(NumMissingHyphenEndingId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 56),
        new(GrammarSubjectVerbAgreementId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 55),
        new(SpellingRealWordId, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 54),
        new(GrammarInfinitiveGovernmentId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 53),
        new(NumRomanCyrillicId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 52),

        // Tier 4: Core Spelling (35-49)
        new(SpellingErrorId, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Document, 45),
        new(SpellingUnknownWordId, DiagnosticCategory.Spelling, DiagnosticSeverity.Warning, AnalysisScope.Document, 35),

        // Tier 5: Structural, Punctuation & Typography (20-34)
        new(PunctSpaceBeforeApostropheId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 34),
        new(PunctSpaceAfterApostropheId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 34),
        new(StructuralUnmatchedOpenId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 33),
        new(StructuralUnmatchedCloseId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 33),
        new(StructuralUnpairedQuoteId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 32),
        new(PunctReversedOrMixedQuotesId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 32),
        new(PunctDoubleId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 30),
        new(PunctMalformedEllipsisId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 30),
        new(PunctSpaceBeforeId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 29),
        new(NumSpacedRangeId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 29),
        new(NumWrongDashRangeId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 29),
        new(PunctMissingSpaceAfterId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 28),
        new(PunctDoubleHyphenId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 27),
        new(PunctHyphenForDashId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 27),
        new(PunctMissingSpaceDashId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 26),
        new(PunctSpaceInsideQuotesId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 25),
        new(PunctSpaceInsideParenthesesId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 25),
        new(NumMissingSpacePercentId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 25),
        new(PunctMissingSpaceBeforeParenthesisId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 24),
        new(NumMissingSpaceUnitId, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 24),
        new(SpacingMultipleSpacesId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 22),
        new(SpacingTrailingWhitespaceId, DiagnosticCategory.Spacing, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 21),

        // Tier 6: Case & Style (1-19)
        new(CaseInvertedId, DiagnosticCategory.Style, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 18),
        new(CaseMixedId, DiagnosticCategory.Style, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 15),
        new(CaseSentenceStartId, DiagnosticCategory.Style, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 14),
        new(PunctExcessiveExclamationId, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 10),
        new(PunctExcessiveQuestionId, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 10)
    ];

    public static IReadOnlyDictionary<RuleId, RuleDescriptor> RulesById { get; } =
        AllRules.ToFrozenDictionary(static r => r.Id);

    public static RuleDescriptor Get(RuleId ruleId) => RulesById[ruleId];
}
