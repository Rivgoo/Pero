using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;

namespace Pero.Languages.Uk_UA;

/// <summary>
/// Single authoritative catalog of all 83 Ukrainian rule identifiers, categories, default severities,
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

    // Tier 5A: UPAS Syntactic Punctuation (28 rules)
    public static readonly RuleId PunctCommaBeforeAdversativeId = new("UK_UA_PUNCT_COMMA_BEFORE_ADVERSATIVE");
    public static readonly RuleId PunctCommaBeforeSubordinateId = new("UK_UA_PUNCT_COMMA_BEFORE_SUBORDINATE");
    public static readonly RuleId PunctEmbeddedClauseCloseCommaId = new("UK_UA_PUNCT_EMBEDDED_CLAUSE_CLOSE_COMMA");
    public static readonly RuleId PunctCompoundSubordinatorCommaId = new("UK_UA_PUNCT_COMPOUND_SUBORDINATOR_COMMA");
    public static readonly RuleId PunctCommaConjunctionCollisionId = new("UK_UA_PUNCT_COMMA_CONJUNCTION_COLLISION");
    public static readonly RuleId PunctHomogeneousCommaId = new("UK_UA_PUNCT_HOMOGENEOUS_COMMA");
    public static readonly RuleId PunctPairedConjunctionCommaId = new("UK_UA_PUNCT_PAIRED_CONJUNCTION_COMMA");
    public static readonly RuleId PunctForbiddenCommaIdiomId = new("UK_UA_PUNCT_FORBIDDEN_COMMA_IDIOM");
    public static readonly RuleId PunctParticipialDetachmentId = new("UK_UA_PUNCT_PARTICIPIAL_DETACHMENT");
    public static readonly RuleId PunctGerundialDetachmentId = new("UK_UA_PUNCT_GERUNDIAL_DETACHMENT");
    public static readonly RuleId PunctComparativeCommaId = new("UK_UA_PUNCT_COMPARATIVE_COMMA");
    public static readonly RuleId PunctDetachedObjectOrClarifyingId = new("UK_UA_PUNCT_DETACHED_OBJECT_OR_CLARIFYING");
    public static readonly RuleId PunctParentheticalCommaId = new("UK_UA_PUNCT_PARENTHETICAL_COMMA");
    public static readonly RuleId PunctFalseParentheticalCommaId = new("UK_UA_PUNCT_FALSE_PARENTHETICAL_COMMA");
    public static readonly RuleId PunctFusedParentheticalCommaId = new("UK_UA_PUNCT_FUSED_PARENTHETICAL_COMMA");
    public static readonly RuleId PunctVocativeCommaId = new("UK_UA_PUNCT_VOCATIVE_COMMA");
    public static readonly RuleId PunctInterjectionOrResponseCommaId = new("UK_UA_PUNCT_INTERJECTION_OR_RESPONSE_COMMA");
    public static readonly RuleId PunctPredicateDashId = new("UK_UA_PUNCT_PREDICATE_DASH");
    public static readonly RuleId PunctGeneralizingColonOrDashId = new("UK_UA_PUNCT_GENERALIZING_COLON_OR_DASH");
    public static readonly RuleId PunctProperOrRangeDashId = new("UK_UA_PUNCT_PROPER_OR_RANGE_DASH");
    public static readonly RuleId PunctUnbalancedPairedDashId = new("UK_UA_PUNCT_UNBALANCED_PAIRED_DASH");
    public static readonly RuleId PunctDirectSpeechFormatId = new("UK_UA_PUNCT_DIRECT_SPEECH_FORMAT");
    public static readonly RuleId PunctQuoteTerminalPlacementId = new("UK_UA_PUNCT_QUOTE_TERMINAL_PLACEMENT");
    public static readonly RuleId PunctParenTerminalAndMarkPlacementId = new("UK_UA_PUNCT_PAREN_TERMINAL_AND_MARK_PLACEMENT");
    public static readonly RuleId PunctAbbreviationDotId = new("UK_UA_PUNCT_ABBREVIATION_DOT");
    public static readonly RuleId PunctIndirectQuestionMarkId = new("UK_UA_PUNCT_INDIRECT_QUESTION_MARK");
    public static readonly RuleId PunctEllipsisCombinationId = new("UK_UA_PUNCT_ELLIPSIS_COMBINATION");
    public static readonly RuleId PunctRubricationConsistencyId = new("UK_UA_PUNCT_RUBRICATION_CONSISTENCY");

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

        // Tier 5A: UPAS Syntactic Punctuation (36-44)
        new(PunctDirectSpeechFormatId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 44),
        new(PunctQuoteTerminalPlacementId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 44),
        new(PunctParenTerminalAndMarkPlacementId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 43),
        new(PunctAbbreviationDotId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 43),
        new(PunctEllipsisCombinationId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 42),
        new(PunctIndirectQuestionMarkId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 42),
        new(PunctRubricationConsistencyId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Paragraph, 41),
        new(PunctCommaBeforeAdversativeId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 41),
        new(PunctCommaBeforeSubordinateId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 41),
        new(PunctEmbeddedClauseCloseCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 40),
        new(PunctCompoundSubordinatorCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 40),
        new(PunctCommaConjunctionCollisionId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 40),
        new(PunctHomogeneousCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 39),
        new(PunctPairedConjunctionCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 39),
        new(PunctForbiddenCommaIdiomId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 42),
        new(PunctParticipialDetachmentId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 39),
        new(PunctGerundialDetachmentId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 39),
        new(PunctComparativeCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 38),
        new(PunctDetachedObjectOrClarifyingId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 38),
        new(PunctParentheticalCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 38),
        new(PunctFalseParentheticalCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 41),
        new(PunctFusedParentheticalCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 41),
        new(PunctVocativeCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 38),
        new(PunctInterjectionOrResponseCommaId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 37),
        new(PunctPredicateDashId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 37),
        new(PunctGeneralizingColonOrDashId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 37),
        new(PunctProperOrRangeDashId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 36),
        new(PunctUnbalancedPairedDashId, DiagnosticCategory.Punctuation, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 36),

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
