using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Morphology;
using Pero.Core.Pipeline;
using Pero.Engine.Analysis;
using Pero.Engine.Data.Ngrams;
using Pero.Engine.Structure;
using Pero.Formats.Hashing;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Rules.Grammar;

/// <summary>
/// Post-spelling high-precision Ukrainian morphosyntactic agreement &amp; inflection validator.
/// Consumes <see cref="IUkSyntacticChunkLayer"/> conflict attributions produced by bidirectional AC-3
/// and synthesizes deterministic paradigm repairs via <see cref="InflectionalRepairEngine"/> while
/// enforcing strict false-positive immunity gates (claimed spans, proper nouns, abbreviations,
/// Russian prose sentences, user-lexicon words, and direct governor-culprit idiom bigram suppression).
/// </summary>
public sealed class MorphosyntacticAgreementAnalyzer : BaseSentenceAnalyzer
{
    private readonly MorphologyAgreementProfile _profile;
    private readonly InflectionalRepairEngine _repairEngine;
    private readonly NgramLanguageModel _ngramModel;
    private readonly IUkrainianSegmentationProfile? _segmentationProfile;
    private readonly ArtifactsProfile? _artifactsProfile;

    public MorphosyntacticAgreementAnalyzer(
        MorphologyAgreementProfile profile,
        InflectionalRepairEngine repairEngine,
        NgramLanguageModel ngramModel,
        IUkrainianSegmentationProfile? segmentationProfile = null,
        ArtifactsProfile? artifactsProfile = null)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(repairEngine);
        ArgumentNullException.ThrowIfNull(ngramModel);

        _profile = profile;
        _repairEngine = repairEngine;
        _ngramModel = ngramModel;
        _segmentationProfile = segmentationProfile;
        _artifactsProfile = artifactsProfile;
    }

    public override string Name => "MorphosyntacticAgreement";
    public override AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;

    public override IReadOnlyCollection<RuleDescriptor> SupportedRules { get; } =
    [
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarPrepositionCaseId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarAdjNounAgreementId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarNumeralAgreementId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarSubjectVerbAgreementId),
        UkrainianRuleCatalog.Get(UkrainianRuleCatalog.GrammarInfinitiveGovernmentId)
    ];

    protected override void Execute(Sentence sentence, IAnalysisContext context, IDiagnosticCollector collector)
    {
        if (!context.Document.Annotations.TryGetLayer<IMorphologyLayer>(out IMorphologyLayer? morphLayer) ||
            !context.Document.Annotations.TryGetLayer<IUkSyntacticChunkLayer>(out IUkSyntacticChunkLayer? syntacticLayer))
        {
            return;
        }

        IReadOnlyList<AgreementConflict> conflicts = syntacticLayer.GetSentenceConflicts(sentence.SentenceIndex);
        if (conflicts.Count == 0)
            return;

        if (IsRussianProseSentence(sentence.Tokens))
            return;

        context.Document.Annotations.TryGetLayer<IArtifactClaimLayer>(out IArtifactClaimLayer? claimLayer);
        var reportedCulprits = new HashSet<int>();

        for (int i = 0; i < conflicts.Count; i++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            AgreementConflict conflict = conflicts[i];
            RuleId ruleId = MapConflictToRuleId(conflict.Relation);
            if (!collector.IsRuleEnabled(ruleId))
                continue;

            if (!reportedCulprits.Add(conflict.CulpritTokenDocIndex))
                continue;

            Token? culprit = TryGetDocumentToken(context.Document, conflict.CulpritTokenDocIndex);
            Token? governor = TryGetDocumentToken(context.Document, conflict.GovernorTokenDocIndex);
            if (culprit is not { Kind: TokenKind.Word } || governor is not { Kind: TokenKind.Word })
                continue;

            if (!PassesImmunityGuards(sentence, culprit, governor, morphLayer, claimLayer, context))
                continue;

            IReadOnlyList<MorphologicalEntry> culpritEntries = morphLayer.GetCandidates(culprit.DocumentIndex);
            if (culpritEntries.Count == 0)
                continue;

            string culpritNorm = UkrainianWordNormalizer.NormalizeForLexicon(culprit.NormalizedText);
            string governorNorm = UkrainianWordNormalizer.NormalizeForLexicon(governor.NormalizedText);

            if (HasContiguousIdiomBigramImmunity(sentence, culprit, governor, culpritNorm, governorNorm, conflict.Relation))
                continue;

            (ulong prevHash, ulong nextHash) = ResolveImmediateNeighborHashes(sentence, culprit);
            var repairQuery = new RepairQuery(
                culpritNorm,
                culpritEntries,
                conflict,
                prevHash,
                nextHash,
                Math.Min(3, context.Profile.MaxSuggestionsPerDiagnostic));

            IReadOnlyList<InflectedRepairCandidate> repairs = _repairEngine.GenerateRepairs(in repairQuery);
            if (repairs.Count == 0)
                continue;

            EmitInflectedDiagnostic(culprit, governor, repairs, ruleId, collector);
        }
    }

    private void EmitInflectedDiagnostic(
        Token culprit,
        Token governor,
        IReadOnlyList<InflectedRepairCandidate> repairs,
        RuleId ruleId,
        IDiagnosticCollector collector)
    {
        char userApostrophe = UkrainianWordNormalizer.DetectUserApostrophe(culprit.Text.AsSpan());
        var fixes = new List<SuggestedFix>(repairs.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);

        for (int i = 0; i < repairs.Count; i++)
        {
            string restored = UkrainianWordNormalizer.RestoreApostropheStyle(repairs[i].Form, userApostrophe);
            string formatted = MatchCapitalization(restored, culprit);

            if (string.Equals(formatted, culprit.Text, StringComparison.Ordinal) || !seen.Add(formatted))
                continue;

            float fixConfidence = Math.Clamp(0.92f - (i * 0.05f), 0.70f, 0.95f);
            fixes.Add(SuggestedFix.Replace(culprit.Span, formatted, fixConfidence));
        }

        if (fixes.Count == 0)
            return;

        var messageArgs = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["word"] = culprit.Text,
            ["suggestion"] = fixes[0].Edits[0].ReplacementText,
            ["governor"] = governor.Text
        };

        ReportFixes(collector, culprit, ruleId, fixes, messageArgs, confidence: fixes[0].Confidence);
    }

    private bool PassesImmunityGuards(
        Sentence sentence,
        Token culprit,
        Token governor,
        IMorphologyLayer morphLayer,
        IArtifactClaimLayer? claimLayer,
        IAnalysisContext context)
    {
        if (!morphLayer.IsKnownWord(culprit.DocumentIndex) || !morphLayer.IsKnownWord(governor.DocumentIndex))
            return false;

        if (claimLayer is not null && (claimLayer.IsClaimed(culprit.Span) || claimLayer.IsClaimed(governor.Span)))
            return false;

        if (culprit.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
            governor.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic))
        {
            return false;
        }

        string culpritNorm = UkrainianWordNormalizer.NormalizeForLexicon(culprit.NormalizedText);
        if (IsUserOrSessionProtected(culprit.NormalizedText, culpritNorm, context))
            return false;

        if (culprit.HasTrait(TokenTraits.AllUpper) && culprit.Text.Length >= 2)
            return false;

        if (IsMidSentenceProperNoun(sentence, culprit))
            return false;

        if (IsAbbreviationToken(sentence, culprit) || IsAbbreviationToken(sentence, governor))
            return false;

        return true;
    }

    private bool HasContiguousIdiomBigramImmunity(
        Sentence sentence,
        Token culprit,
        Token governor,
        string culpritNorm,
        string governorNorm,
        ConflictRelationKind relation)
    {
        if (_ngramModel.IsEmpty)
            return false;

        byte baseThreshold = _profile.RepairThresholds.MinOriginalBigramToSuppress;
        byte threshold = relation is ConflictRelationKind.SubjectVerbAgreement or ConflictRelationKind.ModalInfinitiveGovernment
            ? Math.Max((byte)110, baseThreshold)
            : baseThreshold;
        ulong culpHash = MurmurHash3.Hash(culpritNorm);

        if (AreContiguousWords(sentence, governor, culprit))
        {
            ulong govHash = MurmurHash3.Hash(governorNorm);
            byte directBi = governor.DocumentIndex < culprit.DocumentIndex
                ? _ngramModel.GetBigramScore(govHash, culpHash)
                : _ngramModel.GetBigramScore(culpHash, govHash);

            if (directBi >= threshold)
                return true;
        }
        else if (governor.DocumentIndex < culprit.DocumentIndex)
        {
            Token? prev = sentence.GetPreviousSignificantToken(culprit);
            if (prev is { Kind: TokenKind.Word } && prev.DocumentIndex > governor.DocumentIndex)
            {
                ulong prevHash = MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prev.NormalizedText));
                if (_ngramModel.GetBigramScore(prevHash, culpHash) >= threshold)
                    return true;
            }
        }

        return false;
    }

    private bool IsRussianProseSentence(IReadOnlyList<Token> tokens)
    {
        int totalWords = 0;
        int ruSignals = 0;

        for (int i = 0; i < tokens.Count; i++)
        {
            Token tok = tokens[i];
            if (tok.Kind != TokenKind.Word)
                continue;

            totalWords++;
            if (tok.HasTrait(TokenTraits.ContainsRussianOnlyCyrillic) ||
                (_artifactsProfile is not null && _artifactsProfile.RuSentenceGuardWords.Contains(tok.NormalizedText)))
            {
                ruSignals++;
            }
        }

        return (ruSignals >= 3 && (ruSignals * 2) >= totalWords) || (ruSignals >= 2 && totalWords <= 4);
    }

    private bool IsAbbreviationToken(Sentence sentence, Token token)
    {
        Token? next = sentence.GetNextToken(token);
        if (next is not { Kind: TokenKind.Punctuation, Text: "." } ||
            !next.HasTrait(TokenTraits.AdjacentToPrevious))
        {
            return false;
        }

        if (token.Text.Length == 1)
            return true;

        if (_segmentationProfile is not null && sentence.GetNextSignificantToken(next) is not null)
        {
            string lower = UkrainianWordNormalizer.NormalizeForLexicon(token.NormalizedText);
            return _segmentationProfile.StructuralAbbreviations.Contains(lower) ||
                   _segmentationProfile.TitleAbbreviations.Contains(lower) ||
                   _segmentationProfile.UnitAbbreviations.Contains(lower);
        }

        return false;
    }

    private static bool AreContiguousWords(Sentence sentence, Token a, Token b)
    {
        if (a.DocumentIndex < b.DocumentIndex)
            return ReferenceEquals(sentence.GetNextSignificantToken(a), b);

        return ReferenceEquals(sentence.GetNextSignificantToken(b), a);
    }

    private static (ulong PrevHash, ulong NextHash) ResolveImmediateNeighborHashes(Sentence sentence, Token target)
    {
        Token? prev = sentence.GetPreviousSignificantToken(target);
        Token? next = sentence.GetNextSignificantToken(target);

        ulong prevHash = prev is { Kind: TokenKind.Word }
            ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(prev.NormalizedText))
            : 0UL;
        ulong nextHash = next is { Kind: TokenKind.Word }
            ? MurmurHash3.Hash(UkrainianWordNormalizer.NormalizeForLexicon(next.NormalizedText))
            : 0UL;

        return (prevHash, nextHash);
    }

    private static bool IsUserOrSessionProtected(string rawNormalized, string lexiconNormalized, IAnalysisContext context)
    {
        if (context.Profile.SessionIgnoredWords is { Count: > 0 } ignored &&
            (ignored.Contains(rawNormalized) || ignored.Contains(lexiconNormalized)))
        {
            return true;
        }

        return context.UserLexicon is not null &&
               (context.UserLexicon.Contains(rawNormalized.AsSpan()) ||
                context.UserLexicon.Contains(lexiconNormalized.AsSpan()));
    }

    private static bool IsMidSentenceProperNoun(Sentence sentence, Token token)
    {
        if (!token.HasTrait(TokenTraits.StartsUpper))
            return false;

        for (int i = 0; i < sentence.Tokens.Count; i++)
        {
            Token t = sentence.Tokens[i];
            if (t.Kind == TokenKind.Word)
                return t.DocumentIndex != token.DocumentIndex;
        }

        return false;
    }

    private static Token? TryGetDocumentToken(AnalyzedDocument document, int documentIndex) =>
        (uint)documentIndex < (uint)document.Tokens.Count ? document.Tokens[documentIndex] : null;

    private static RuleId MapConflictToRuleId(ConflictRelationKind relation) =>
        relation switch
        {
            ConflictRelationKind.PrepositionCase => UkrainianRuleCatalog.GrammarPrepositionCaseId,
            ConflictRelationKind.AdjectiveNounAgreement => UkrainianRuleCatalog.GrammarAdjNounAgreementId,
            ConflictRelationKind.NumeralNounAgreement => UkrainianRuleCatalog.GrammarNumeralAgreementId,
            ConflictRelationKind.NumeralGenderAgreement => UkrainianRuleCatalog.GrammarNumeralAgreementId,
            ConflictRelationKind.SubjectVerbAgreement => UkrainianRuleCatalog.GrammarSubjectVerbAgreementId,
            ConflictRelationKind.ModalInfinitiveGovernment => UkrainianRuleCatalog.GrammarInfinitiveGovernmentId,
            _ => UkrainianRuleCatalog.GrammarAdjNounAgreementId
        };

    private static string MatchCapitalization(string suggestion, Token originalToken)
    {
        string original = originalToken.Text;
        if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(suggestion))
            return suggestion;

        if (originalToken.HasTrait(TokenTraits.AllUpper) && original.Length > 1)
            return suggestion.ToUpper(UkrainianLexer.UkCulture);

        return char.IsUpper(original[0])
            ? char.ToUpper(suggestion[0], UkrainianLexer.UkCulture) + suggestion[1..]
            : suggestion;
    }
}
