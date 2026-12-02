using System.Collections.Frozen;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Languages.Uk_UA.Components.Lexing;

namespace Pero.Languages.Uk_UA.Configuration;

internal sealed class PunctuationAssetDto
{
    public List<string> StrictParentheticals { get; set; } = [];
    public List<string> AmbiguousParentheticals { get; set; } = [];
    public List<string> NonParentheticalFalseFriends { get; set; } = [];
    public List<string> CompoundSubordinatingConjunctions { get; set; } = [];
    public List<string> CoordinatingCopulativeConjunctions { get; set; } = [];
    public List<string> CoordinatingDisjunctiveConjunctions { get; set; } = [];
    public List<string> AdversativeConjunctions { get; set; } = [];
    public List<string> SubordinatingConjunctions { get; set; } = [];
    public List<string> RelativeConnectives { get; set; } = [];
    public List<string> ComparativeConjunctions { get; set; } = [];
    public List<string> AdditiveMarkers { get; set; } = [];
    public List<string> ExplanatoryMarkers { get; set; } = [];
    public List<string> PairedConjunctionOpenings { get; set; } = [];
    public List<string> PairedConjunctionClosings { get; set; } = [];
    public List<string> DetachedObjectPrepositions { get; set; } = [];
    public List<string> DerivedAdverbialPrepositions { get; set; } = [];
    public List<string> StrictModalPredicatives { get; set; } = [];
    public List<string> StatePredicativeAdverbs { get; set; } = [];
    public List<string> DemonstrativeCorrelatives { get; set; } = [];
    public List<string> PredicativeCopulaCues { get; set; } = [];
    public List<string> GeneralizingWords { get; set; } = [];
    public List<string> SpeechAttributionVerbs { get; set; } = [];
    public List<string> DegreeOrNegationModifiers { get; set; } = [];
    public List<string> AffirmativeNegativeWords { get; set; } = [];
    public List<string> InterrogativeWords { get; set; } = [];
    public List<string> AdverbializedGerunds { get; set; } = [];
    public List<string> VerbHeadedNonCommaIdioms { get; set; } = [];
    public List<string> FixedNonCommaIdioms { get; set; } = [];
    public List<string> GoalMotionVerbLemmas { get; set; } = [];
    public List<string> AbbreviationsNoDot { get; set; } = [];
    public List<string> AbbreviationsRequireDot { get; set; } = [];
}

/// <summary>
/// Immutable, normalized closed-class lexicon and multi-word expression (MWE) profile
/// compiled from <c>punctuation_rules.json</c> for O(1) UPAS token flagging and syntactic topology parsing.
/// </summary>
public sealed class PunctuationProfile
{
    private PunctuationProfile(
        FrozenSet<string> strictParentheticals,
        FrozenSet<string> singleWordStrictParentheticals,
        FrozenSet<string> ambiguousParentheticals,
        FrozenSet<string> singleWordAmbiguousParentheticals,
        FrozenSet<string> nonParentheticalFalseFriends,
        FrozenSet<string> compoundSubordinatingConjunctions,
        FrozenSet<string> coordinatingCopulativeConjunctions,
        FrozenSet<string> coordinatingDisjunctiveConjunctions,
        FrozenSet<string> singleWordCoordinatingDisjunctive,
        FrozenSet<string> adversativeConjunctions,
        FrozenSet<string> singleWordAdversativeConjunctions,
        FrozenSet<string> subordinatingConjunctions,
        FrozenSet<string> relativeConnectives,
        FrozenSet<string> comparativeConjunctions,
        FrozenSet<string> additiveMarkers,
        FrozenSet<string> singleWordAdditiveMarkers,
        FrozenSet<string> explanatoryMarkers,
        FrozenSet<string> singleWordExplanatoryMarkers,
        FrozenSet<string> pairedConjunctionOpenings,
        FrozenSet<string> pairedConjunctionClosings,
        FrozenSet<string> detachedObjectPrepositions,
        FrozenSet<string> singleWordDetachedObjectPrepositions,
        FrozenSet<string> derivedAdverbialPrepositions,
        FrozenSet<string> singleWordDerivedAdverbialPrepositions,
        FrozenSet<string> strictModalPredicatives,
        FrozenSet<string> statePredicativeAdverbs,
        FrozenSet<string> demonstrativeCorrelatives,
        FrozenSet<string> predicativeCopulaCues,
        FrozenSet<string> singleWordPredicativeCopulaCues,
        FrozenSet<string> generalizingWords,
        FrozenSet<string> speechAttributionVerbs,
        FrozenSet<string> degreeOrNegationModifiers,
        FrozenSet<string> affirmativeNegativeWords,
        FrozenSet<string> singleWordAffirmativeNegativeWords,
        FrozenSet<string> interrogativeWords,
        FrozenSet<string> adverbializedGerunds,
        FrozenSet<string> verbHeadedNonCommaIdioms,
        FrozenSet<string> fixedNonCommaIdioms,
        FrozenSet<string> goalMotionVerbLemmas,
        FrozenSet<string> abbreviationsNoDot,
        FrozenSet<string> abbreviationsRequireDot)
    {
        StrictParentheticals = strictParentheticals;
        SingleWordStrictParentheticals = singleWordStrictParentheticals;
        AmbiguousParentheticals = ambiguousParentheticals;
        SingleWordAmbiguousParentheticals = singleWordAmbiguousParentheticals;
        NonParentheticalFalseFriends = nonParentheticalFalseFriends;
        CompoundSubordinatingConjunctions = compoundSubordinatingConjunctions;
        CoordinatingCopulativeConjunctions = coordinatingCopulativeConjunctions;
        CoordinatingDisjunctiveConjunctions = coordinatingDisjunctiveConjunctions;
        SingleWordCoordinatingDisjunctive = singleWordCoordinatingDisjunctive;
        AdversativeConjunctions = adversativeConjunctions;
        SingleWordAdversativeConjunctions = singleWordAdversativeConjunctions;
        SubordinatingConjunctions = subordinatingConjunctions;
        RelativeConnectives = relativeConnectives;
        ComparativeConjunctions = comparativeConjunctions;
        AdditiveMarkers = additiveMarkers;
        SingleWordAdditiveMarkers = singleWordAdditiveMarkers;
        ExplanatoryMarkers = explanatoryMarkers;
        SingleWordExplanatoryMarkers = singleWordExplanatoryMarkers;
        PairedConjunctionOpenings = pairedConjunctionOpenings;
        PairedConjunctionClosings = pairedConjunctionClosings;
        DetachedObjectPrepositions = detachedObjectPrepositions;
        SingleWordDetachedObjectPrepositions = singleWordDetachedObjectPrepositions;
        DerivedAdverbialPrepositions = derivedAdverbialPrepositions;
        SingleWordDerivedAdverbialPrepositions = singleWordDerivedAdverbialPrepositions;
        StrictModalPredicatives = strictModalPredicatives;
        StatePredicativeAdverbs = statePredicativeAdverbs;
        DemonstrativeCorrelatives = demonstrativeCorrelatives;
        PredicativeCopulaCues = predicativeCopulaCues;
        SingleWordPredicativeCopulaCues = singleWordPredicativeCopulaCues;
        GeneralizingWords = generalizingWords;
        SpeechAttributionVerbs = speechAttributionVerbs;
        DegreeOrNegationModifiers = degreeOrNegationModifiers;
        AffirmativeNegativeWords = affirmativeNegativeWords;
        SingleWordAffirmativeNegativeWords = singleWordAffirmativeNegativeWords;
        InterrogativeWords = interrogativeWords;
        AdverbializedGerunds = adverbializedGerunds;
        VerbHeadedNonCommaIdioms = verbHeadedNonCommaIdioms;
        FixedNonCommaIdioms = fixedNonCommaIdioms;
        GoalMotionVerbLemmas = goalMotionVerbLemmas;
        AbbreviationsNoDot = abbreviationsNoDot;
        AbbreviationsRequireDot = abbreviationsRequireDot;
    }

    public static PunctuationProfile Empty { get; } = new(
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty, FrozenSet<string>.Empty,
        FrozenSet<string>.Empty);

    public FrozenSet<string> StrictParentheticals { get; }
    public FrozenSet<string> SingleWordStrictParentheticals { get; }
    public FrozenSet<string> AmbiguousParentheticals { get; }
    public FrozenSet<string> SingleWordAmbiguousParentheticals { get; }
    public FrozenSet<string> NonParentheticalFalseFriends { get; }
    public FrozenSet<string> CompoundSubordinatingConjunctions { get; }
    public FrozenSet<string> CoordinatingCopulativeConjunctions { get; }
    public FrozenSet<string> CoordinatingDisjunctiveConjunctions { get; }
    public FrozenSet<string> SingleWordCoordinatingDisjunctive { get; }
    public FrozenSet<string> AdversativeConjunctions { get; }
    public FrozenSet<string> SingleWordAdversativeConjunctions { get; }
    public FrozenSet<string> SubordinatingConjunctions { get; }
    public FrozenSet<string> RelativeConnectives { get; }
    public FrozenSet<string> ComparativeConjunctions { get; }
    public FrozenSet<string> AdditiveMarkers { get; }
    public FrozenSet<string> SingleWordAdditiveMarkers { get; }
    public FrozenSet<string> ExplanatoryMarkers { get; }
    public FrozenSet<string> SingleWordExplanatoryMarkers { get; }
    public FrozenSet<string> PairedConjunctionOpenings { get; }
    public FrozenSet<string> PairedConjunctionClosings { get; }
    public FrozenSet<string> DetachedObjectPrepositions { get; }
    public FrozenSet<string> SingleWordDetachedObjectPrepositions { get; }
    public FrozenSet<string> DerivedAdverbialPrepositions { get; }
    public FrozenSet<string> SingleWordDerivedAdverbialPrepositions { get; }
    public FrozenSet<string> StrictModalPredicatives { get; }
    public FrozenSet<string> StatePredicativeAdverbs { get; }
    public FrozenSet<string> DemonstrativeCorrelatives { get; }
    public FrozenSet<string> PredicativeCopulaCues { get; }
    public FrozenSet<string> SingleWordPredicativeCopulaCues { get; }
    public FrozenSet<string> GeneralizingWords { get; }
    public FrozenSet<string> SpeechAttributionVerbs { get; }
    public FrozenSet<string> DegreeOrNegationModifiers { get; }
    public FrozenSet<string> AffirmativeNegativeWords { get; }
    public FrozenSet<string> SingleWordAffirmativeNegativeWords { get; }
    public FrozenSet<string> InterrogativeWords { get; }
    public FrozenSet<string> AdverbializedGerunds { get; }
    public FrozenSet<string> VerbHeadedNonCommaIdioms { get; }
    public FrozenSet<string> FixedNonCommaIdioms { get; }
    public FrozenSet<string> GoalMotionVerbLemmas { get; }
    public FrozenSet<string> AbbreviationsNoDot { get; }
    public FrozenSet<string> AbbreviationsRequireDot { get; }

    internal static Result<PunctuationProfile> FromDto(PunctuationAssetDto dto)
    {
        ArgumentNullException.ThrowIfNull(dto);

        if (!TryNormalizeSet(dto.StrictParentheticals, "strictParentheticals", out FrozenSet<string> strictParen, out string? error) ||
            !TryNormalizeSet(dto.AmbiguousParentheticals, "ambiguousParentheticals", out FrozenSet<string> ambigParen, out error) ||
            !TryNormalizeSet(dto.NonParentheticalFalseFriends, "nonParentheticalFalseFriends", out FrozenSet<string> falseFriends, out error) ||
            !TryNormalizeSet(dto.CompoundSubordinatingConjunctions, "compoundSubordinatingConjunctions", out FrozenSet<string> compSub, out error) ||
            !TryNormalizeSet(dto.CoordinatingCopulativeConjunctions, "coordinatingCopulativeConjunctions", out FrozenSet<string> coordCop, out error) ||
            !TryNormalizeSet(dto.CoordinatingDisjunctiveConjunctions, "coordinatingDisjunctiveConjunctions", out FrozenSet<string> coordDisj, out error) ||
            !TryNormalizeSet(dto.AdversativeConjunctions, "adversativeConjunctions", out FrozenSet<string> adversative, out error) ||
            !TryNormalizeSet(dto.SubordinatingConjunctions, "subordinatingConjunctions", out FrozenSet<string> subord, out error) ||
            !TryNormalizeSet(dto.RelativeConnectives, "relativeConnectives", out FrozenSet<string> relatives, out error) ||
            !TryNormalizeSet(dto.ComparativeConjunctions, "comparativeConjunctions", out FrozenSet<string> comparatives, out error) ||
            !TryNormalizeSet(dto.AdditiveMarkers, "additiveMarkers", out FrozenSet<string> additives, out error) ||
            !TryNormalizeSet(dto.ExplanatoryMarkers, "explanatoryMarkers", out FrozenSet<string> explanatory, out error) ||
            !TryNormalizeSet(dto.PairedConjunctionOpenings, "pairedConjunctionOpenings", out FrozenSet<string> pairedOpen, out error) ||
            !TryNormalizeSet(dto.PairedConjunctionClosings, "pairedConjunctionClosings", out FrozenSet<string> pairedClose, out error) ||
            !TryNormalizeSet(dto.DetachedObjectPrepositions, "detachedObjectPrepositions", out FrozenSet<string> detachedObj, out error) ||
            !TryNormalizeSet(dto.DerivedAdverbialPrepositions, "derivedAdverbialPrepositions", out FrozenSet<string> derivedPrep, out error) ||
            !TryNormalizeSet(dto.StrictModalPredicatives, "strictModalPredicatives", out FrozenSet<string> strictModal, out error) ||
            !TryNormalizeSet(dto.StatePredicativeAdverbs, "statePredicativeAdverbs", out FrozenSet<string> stateAdv, out error) ||
            !TryNormalizeSet(dto.DemonstrativeCorrelatives, "demonstrativeCorrelatives", out FrozenSet<string> demonstratives, out error) ||
            !TryNormalizeSet(dto.PredicativeCopulaCues, "predicativeCopulaCues", out FrozenSet<string> predCues, out error) ||
            !TryNormalizeSet(dto.GeneralizingWords, "generalizingWords", out FrozenSet<string> generalizing, out error) ||
            !TryNormalizeSet(dto.SpeechAttributionVerbs, "speechAttributionVerbs", out FrozenSet<string> speechVerbs, out error) ||
            !TryNormalizeSet(dto.DegreeOrNegationModifiers, "degreeOrNegationModifiers", out FrozenSet<string> degreeMods, out error) ||
            !TryNormalizeSet(dto.AffirmativeNegativeWords, "affirmativeNegativeWords", out FrozenSet<string> affirmNeg, out error) ||
            !TryNormalizeSet(dto.InterrogativeWords, "interrogativeWords", out FrozenSet<string> interrogatives, out error) ||
            !TryNormalizeSet(dto.AdverbializedGerunds, "adverbializedGerunds", out FrozenSet<string> advGerunds, out error) ||
            !TryNormalizeSet(dto.VerbHeadedNonCommaIdioms, "verbHeadedNonCommaIdioms", out FrozenSet<string> verbIdioms, out error) ||
            !TryNormalizeSet(dto.FixedNonCommaIdioms, "fixedNonCommaIdioms", out FrozenSet<string> fixedIdioms, out error) ||
            !TryNormalizeSet(dto.GoalMotionVerbLemmas, "goalMotionVerbLemmas", out FrozenSet<string> goalVerbs, out error) ||
            !TryNormalizeSet(dto.AbbreviationsNoDot, "abbreviationsNoDot", out FrozenSet<string> abbrNoDot, out error) ||
            !TryNormalizeSet(dto.AbbreviationsRequireDot, "abbreviationsRequireDot", out FrozenSet<string> abbrDot, out error))
        {
            return EngineErrors.InvalidAssetSchema("punctuation_rules.json", error!);
        }

        if (subord.Count == 0 || adversative.Count == 0 || compSub.Count == 0)
            return EngineErrors.InvalidAssetSchema("punctuation_rules.json", "Core conjunction categories cannot be empty.");

        return Result<PunctuationProfile>.Ok(new PunctuationProfile(
            strictParen,
            FilterSingleWords(strictParen),
            ambigParen,
            FilterSingleWords(ambigParen),
            falseFriends,
            compSub,
            coordCop,
            coordDisj,
            FilterSingleWords(coordDisj),
            adversative,
            FilterSingleWords(adversative),
            subord,
            relatives,
            comparatives,
            additives,
            FilterSingleWords(additives),
            explanatory,
            FilterSingleWords(explanatory),
            pairedOpen,
            pairedClose,
            detachedObj,
            FilterSingleWords(detachedObj),
            derivedPrep,
            FilterSingleWords(derivedPrep),
            strictModal,
            stateAdv,
            demonstratives,
            predCues,
            FilterSingleWords(predCues),
            generalizing,
            speechVerbs,
            degreeMods,
            affirmNeg,
            FilterSingleWords(affirmNeg),
            interrogatives,
            advGerunds,
            verbIdioms,
            fixedIdioms,
            goalVerbs,
            abbrNoDot,
            abbrDot));
    }

    private static bool TryNormalizeSet(
        List<string>? items,
        string fieldName,
        out FrozenSet<string> result,
        out string? error)
    {
        if (items is null)
        {
            result = FrozenSet<string>.Empty;
            error = $"Field '{fieldName}' cannot be null.";
            return false;
        }

        var normalized = new HashSet<string>(items.Count, StringComparer.Ordinal);
        for (int i = 0; i < items.Count; i++)
        {
            string raw = items[i];
            if (string.IsNullOrWhiteSpace(raw))
            {
                result = FrozenSet<string>.Empty;
                error = $"Field '{fieldName}' contains an empty or whitespace entry at index {i}.";
                return false;
            }

            string clean = UkrainianWordNormalizer.NormalizeForLexicon(raw.Trim().ToLower(UkrainianLexer.UkCulture));
            normalized.Add(clean);
        }

        result = normalized.ToFrozenSet(StringComparer.Ordinal);
        error = null;
        return true;
    }

    private static FrozenSet<string> FilterSingleWords(FrozenSet<string> source)
    {
        var singleWords = new HashSet<string>(StringComparer.Ordinal);
        foreach (string item in source)
        {
            if (!item.Contains(' ', StringComparison.Ordinal))
                singleWords.Add(item);
        }

        return singleWords.ToFrozenSet(StringComparer.Ordinal);
    }
}
