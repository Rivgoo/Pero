using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Engine.Spelling.Kinematics;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
using Pero.Engine.Spelling.RealWord;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Configuration;

internal sealed class SegmentationAssetDto
{
    public List<string> Terminators { get; set; } = [];
    public List<string> ClosingQuotes { get; set; } = [];
    public List<string> StructuralAbbreviations { get; set; } = [];
    public List<string> TitleAbbreviations { get; set; } = [];
    public List<string> UnitAbbreviations { get; set; } = [];
    public List<string> CompoundTokens { get; set; } = [];
}

internal sealed class ReduplicationsAssetDto
{
    public List<string> ValidReduplications { get; set; } = [];
}

internal sealed class OcrDigitReplacementDto
{
    public string Lower { get; set; } = string.Empty;
    public string Upper { get; set; } = string.Empty;
}

internal sealed class ArtifactsAssetDto
{
    public int MinUnconditionalLayoutLength { get; set; } = 4;
    public int MinContextualLayoutLength { get; set; } = 3;
    public Dictionary<string, string> HomoglyphMap { get; set; } = [];
    public Dictionary<string, string> LayoutMap { get; set; } = [];
    public List<string> TwoLetterLayoutTargets { get; set; } = [];
    public Dictionary<string, List<string>> RuToUkMap { get; set; } = [];
    public List<string> RuSentenceGuardWords { get; set; } = [];
    public Dictionary<string, string> JcukenPunctToCharMap { get; set; } = [];
    public Dictionary<string, List<string>> MobileTopRowDigitMap { get; set; } = [];
    public Dictionary<string, string> ShiftDigitToPunctMap { get; set; } = [];
    public Dictionary<string, string> ShiftPunctToDigitMap { get; set; } = [];
    public Dictionary<string, string> HtmlEntityMap { get; set; } = [];
    public Dictionary<string, OcrDigitReplacementDto> OcrDigitMap { get; set; } = [];
    public List<string> AmbiguousOneReplacements { get; set; } = [];
    public List<string> LatinExclusionWords { get; set; } = [];
}

internal sealed class RealWordRulesAssetDto
{
    public float EnergyMarginThreshold { get; set; } = 1.85f;
    public float RareWordEnergyMarginThreshold { get; set; } = 1.45f;
    public float MaxBiomechanicalDistance { get; set; } = 0.45f;
    public byte MinTrigramScore { get; set; } = 60;
    public byte MinLeftBigramScore { get; set; } = 80;
    public byte MinRightBigramScore { get; set; } = 60;
    public int MinSentenceWordCount { get; set; } = 3;
    public Dictionary<string, string> UnconditionalSplitMerges { get; set; } = [];
    public Dictionary<string, string> RussianAutocorrectOverrides { get; set; } = [];
}

internal sealed class NumbersUnitsAssetDto
{
    public Dictionary<string, string> CyrillicToLatinRoman { get; set; } = [];
    public List<string> ValidLatinRomanChars { get; set; } = [];
    public List<string> RomanContextKeywords { get; set; } = [];
    public Dictionary<string, string> EndingFixes { get; set; } = [];
    public List<string> ValidShortEndings { get; set; } = [];
    public List<string> AlphanumericUnitExceptions { get; set; } = [];
}

internal sealed class CapitalizationExceptionsAssetDto
{
    public List<string> BrandAndTechnicalExceptions { get; set; } = [];
}

internal sealed class PrepositionCaseRuleDto
{
    public string Preposition { get; set; } = string.Empty;
    public List<GrammarCase> Cases { get; set; } = [];
    public bool? IsStrictSingleCase { get; set; }
}

internal sealed class NumeralAgreementRuleDto
{
    public List<string> Numerals { get; set; } = [];
    public PartOfSpeech ExpectedPos { get; set; }
    public List<GrammarCase> Cases { get; set; } = [];
    public GrammarNumber Number { get; set; }
    public List<GrammarGender> AllowedGenders { get; set; } = [];
    public bool IsPaucal { get; set; }
    public bool IsQuantifier { get; set; }
    public bool RequiresStrictAgreement { get; set; } = true;
}

internal sealed class GenderedNumeralGroupDto
{
    public string Masculine { get; set; } = string.Empty;
    public string Feminine { get; set; } = string.Empty;
    public string Neuter { get; set; } = string.Empty;
}

internal sealed class PersonalPronounRuleDto
{
    public string Form { get; set; } = string.Empty;
    public GrammarPerson Person { get; set; }
    public GrammarNumber Number { get; set; }
    public GrammarGender Gender { get; set; }
    public GrammarCase Case { get; set; }
}

internal sealed class RepairThresholdsDto
{
    public byte MinOriginalBigramToSuppress { get; set; } = 45;
    public byte MinRepairBigramSupport { get; set; } = 15;
    public int MaxEditDistanceForRealWordRepair { get; set; } = 4;
    public bool EnableSubjectVerbAgreement { get; set; } = true;
}

internal sealed class MorphologyAgreementAssetDto
{
    public int MaxExpandedFormsPerLemma { get; set; } = 16;
    public float CaseMatchBonus { get; set; } = 0.65f;
    public float CaseMismatchPenalty { get; set; } = -0.60f;
    public float UninflectedPenalty { get; set; } = -0.45f;
    public float GenderMatchBonus { get; set; } = 0.20f;
    public float GenderMismatchPenalty { get; set; } = -0.25f;
    public float NumberMatchBonus { get; set; } = 0.25f;
    public float NumberMismatchPenalty { get; set; } = -0.30f;
    public float PosMismatchPenalty { get; set; } = -0.35f;
    public float AnimacyMatchBonus { get; set; } = 0.20f;
    public float AnimacyMismatchPenalty { get; set; } = -0.35f;
    public float PersonMatchBonus { get; set; } = 0.25f;
    public float PersonMismatchPenalty { get; set; } = -0.35f;
    public float InfinitiveMatchBonus { get; set; } = 0.45f;
    public float InfinitiveMismatchPenalty { get; set; } = -0.50f;
    public List<PrepositionCaseRuleDto> PrepositionCases { get; set; } = [];
    public List<NumeralAgreementRuleDto> NumeralAgreements { get; set; } = [];
    public List<GenderedNumeralGroupDto> GenderedNumeralGroups { get; set; } = [];
    public List<string> InfinitiveGoverningPredicates { get; set; } = [];
    public List<string> StrictInfinitivePredicates { get; set; } = [];
    public List<PersonalPronounRuleDto> PersonalPronouns { get; set; } = [];
    public List<string> PronounForms { get; set; } = [];
    public List<string> CopularVerbLemmas { get; set; } = [];
    public List<string> RelativePronominalAdjLemmas { get; set; } = [];
    public List<string> DegreeAdverbs { get; set; } = [];
    public List<string> ClauseBoundaryConjunctions { get; set; } = [];
    public List<string> CoordinatingConjunctions { get; set; } = [];
    public List<string> InterveningParticles { get; set; } = [];
    public RepairThresholdsDto RepairThresholds { get; set; } = new();
}

internal sealed class KeyboardCoordDto
{
    public float X { get; set; }
    public float Y { get; set; }
}

internal sealed class KeyboardBiomechanicsDto
{
    public string Hand { get; set; } = string.Empty;
    public byte Finger { get; set; } = KeyboardKeyGeometry.UnassignedFinger;
    public string? Mirror { get; set; }
}

internal sealed class PenaltyMatrixAssetDto
{
    public List<string> Alphabet { get; set; } = [];
    public Dictionary<string, string> CharAliases { get; set; } = [];
    public List<string> Vowels { get; set; } = [];
    public List<List<string>> PhoneticPairs { get; set; } = [];
    public List<List<string>> CrossOsDiacriticPairs { get; set; } = [];
    public float CrossOsDiacriticPairCost { get; set; } = 0.14f;
    public Dictionary<string, float> InsertionCostOverrides { get; set; } = [];
    public Dictionary<string, float> DeletionCostOverrides { get; set; } = [];
    public float MaxKeyboardDistance { get; set; } = 10.5f;
    public float PhoneticPairCost { get; set; } = 0.20f;
    public float MinKeyboardSubstitutionCost { get; set; } = 0.15f;
    public float KeyboardDistanceWeight { get; set; } = 0.85f;
    public float NonNeighborSubstitutionPenalty { get; set; } = 0f;
    public float DefaultUnknownCharSubstitutionCost { get; set; } = 1.00f;
    public float VowelInsertionCost { get; set; } = 0.70f;
    public float ConsonantInsertionCost { get; set; } = 0.95f;
    public float DefaultDeletionCost { get; set; } = 0.95f;
    public float StartPositionMultiplier { get; set; } = 1.20f;
    public float EndPositionMultiplier { get; set; } = 0.80f;
    public int EndPositionWindowLength { get; set; } = 2;
    public float AnisotropicSigmaX { get; set; } = 1.0f;
    public float AnisotropicSigmaY { get; set; } = 1.25f;
    public float SameFingerMultiplier { get; set; } = 0.85f;
    public float SameHandMultiplier { get; set; } = 0.95f;
    public float CrossHandMultiplier { get; set; } = 1.10f;
    public float MirrorHandSubstitutionCost { get; set; } = 0.45f;
    public float NeighborRadius { get; set; } = 1.38f;
    public Dictionary<string, KeyboardCoordDto> KeyboardCoordinates { get; set; } = [];
    public Dictionary<string, KeyboardBiomechanicsDto> KeyBiomechanics { get; set; } = [];
}

internal sealed class SpellingWeightsDto
{
    public float AlphaEdit { get; set; } = 1.00f;
    public float AlphaTrajectory { get; set; } = 0.25f;
    public float AlphaLexicalFeature { get; set; } = 0.35f;
    public float AlphaUnigram { get; set; } = 0.65f;
    public float AlphaBigram { get; set; } = 0.85f;
    public float AlphaTrigram { get; set; } = 1.25f;
    public float AlphaMorphology { get; set; } = 0.90f;
    public float AlphaSession { get; set; } = 0.80f;
    public float AlphaHeuristic { get; set; } = 0.55f;
    public float MaxUnigramBucket { get; set; } = 31.0f;
    public float MaxNgramByteScore { get; set; } = 255.0f;
    public float AbstentionMaxEditCost { get; set; } = 1.85f;
}

internal sealed class SpellingScoringAssetDto
{
    public SpellingWeightsDto Weights { get; set; } = new();
    public int MinCandidatesBeforeSymSpell { get; set; } = 3;
    public int MinSplitWordLength { get; set; } = 4;
    public float DeepFuzzyTriggerEditCost { get; set; } = 0.65f;
    public float CrossHandTranspositionCost { get; set; } = 0.28f;
    public float SameHandTranspositionCost { get; set; } = 0.45f;
    public float FatFingerDeletionCost { get; set; } = 0.25f;
    public float CollinearGlideDeletionCost { get; set; } = 0.22f;
    public float EdgeNoiseDeletionCost { get; set; } = 0.24f;
    public int FuzzyMaxResults { get; set; } = 5;
    public float FuzzyMaxInitialDistance { get; set; } = 2.0f;
    public int FuzzyMaxNodesVisited { get; set; } = 35_000;
    public bool EnableDeepFuzzyByDefault { get; set; } = true;
    public float HomoglyphDirectEditCost { get; set; } = 0.05f;
    public float HomoglyphDirectConfidence { get; set; } = 0.95f;
    public float ApostropheHeuristicEditCost { get; set; } = 0.25f;
    public float ApostropheHeuristicConfidence { get; set; } = 0.90f;
    public float ConsonantSimplificationEditCost { get; set; } = 0.35f;
    public float ConsonantSimplificationConfidence { get; set; } = 0.85f;
    public float PrefixHeuristicEditCost { get; set; } = 0.35f;
    public float PrefixHeuristicConfidence { get; set; } = 0.85f;
    public float RuleOfNineEditCost { get; set; } = 0.45f;
    public float RuleOfNineConfidence { get; set; } = 0.70f;
    public float SurzhykSuffixEditCost { get; set; } = 0.45f;
    public float SurzhykSuffixConfidence { get; set; } = 0.80f;
    public float VerbEndingEditCost { get; set; } = 0.35f;
    public float VerbEndingConfidence { get; set; } = 0.85f;
    public float SoftSignAndGeminationEditCost { get; set; } = 0.25f;
    public float SoftSignAndGeminationConfidence { get; set; } = 0.88f;
    public float CrossOsDiacriticEditCost { get; set; } = 0.14f;
    public float CrossOsDiacriticConfidence { get; set; } = 0.90f;

    public SpellingScoringWeights ToWeights() =>
        new()
        {
            AlphaEdit = Weights.AlphaEdit,
            AlphaTrajectory = Weights.AlphaTrajectory,
            AlphaLexicalFeature = Weights.AlphaLexicalFeature,
            AlphaUnigram = Weights.AlphaUnigram,
            AlphaBigram = Weights.AlphaBigram,
            AlphaTrigram = Weights.AlphaTrigram,
            AlphaMorphology = Weights.AlphaMorphology,
            AlphaSession = Weights.AlphaSession,
            AlphaHeuristic = Weights.AlphaHeuristic,
            MaxUnigramBucket = Weights.MaxUnigramBucket,
            MaxNgramByteScore = Weights.MaxNgramByteScore,
            AbstentionMaxEditCost = Weights.AbstentionMaxEditCost
        };
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true)]
[JsonSerializable(typeof(SegmentationAssetDto))]
[JsonSerializable(typeof(ReduplicationsAssetDto))]
[JsonSerializable(typeof(ArtifactsAssetDto))]
[JsonSerializable(typeof(RealWordRulesAssetDto))]
[JsonSerializable(typeof(NumbersUnitsAssetDto))]
[JsonSerializable(typeof(CapitalizationExceptionsAssetDto))]
[JsonSerializable(typeof(MorphologyAgreementAssetDto))]
[JsonSerializable(typeof(PenaltyMatrixAssetDto))]
[JsonSerializable(typeof(SpellingScoringAssetDto))]
[JsonSerializable(typeof(PunctuationAssetDto))]
internal sealed partial class UkAssetsJsonContext : JsonSerializerContext
{
}

public sealed record OcrDigitReplacement(char Lower, char Upper);

public sealed class ArtifactsProfile
{
    private ArtifactsProfile(
        int minUnconditionalLayoutLength,
        int minContextualLayoutLength,
        FrozenDictionary<char, char> homoglyphMap,
        FrozenDictionary<char, char> layoutMap,
        FrozenSet<string> twoLetterLayoutTargets,
        FrozenDictionary<char, string[]> ruToUkMap,
        FrozenSet<string> ruSentenceGuardWords,
        FrozenDictionary<char, char> jcukenPunctToCharMap,
        FrozenDictionary<char, char[]> mobileTopRowDigitMap,
        FrozenDictionary<char, char> shiftDigitToPunctMap,
        FrozenDictionary<char, char> shiftPunctToDigitMap,
        FrozenDictionary<string, string> htmlEntityMap,
        FrozenDictionary<char, OcrDigitReplacement> ocrDigitMap,
        IReadOnlyList<char> ambiguousOneReplacements,
        FrozenSet<string> latinExclusionWords)
    {
        MinUnconditionalLayoutLength = minUnconditionalLayoutLength;
        MinContextualLayoutLength = minContextualLayoutLength;
        HomoglyphMap = homoglyphMap;
        LayoutMap = layoutMap;
        TwoLetterLayoutTargets = twoLetterLayoutTargets;
        RuToUkMap = ruToUkMap;
        RuSentenceGuardWords = ruSentenceGuardWords;
        JcukenPunctToCharMap = jcukenPunctToCharMap;
        MobileTopRowDigitMap = mobileTopRowDigitMap;
        ShiftDigitToPunctMap = shiftDigitToPunctMap;
        ShiftPunctToDigitMap = shiftPunctToDigitMap;
        HtmlEntityMap = htmlEntityMap;
        OcrDigitMap = ocrDigitMap;
        AmbiguousOneReplacements = ambiguousOneReplacements;
        LatinExclusionWords = latinExclusionWords;
    }

    public int MinUnconditionalLayoutLength { get; }
    public int MinContextualLayoutLength { get; }
    public FrozenDictionary<char, char> HomoglyphMap { get; }
    public FrozenDictionary<char, char> LayoutMap { get; }
    public FrozenSet<string> TwoLetterLayoutTargets { get; }
    public FrozenDictionary<char, string[]> RuToUkMap { get; }
    public FrozenSet<string> RuSentenceGuardWords { get; }
    public FrozenDictionary<char, char> JcukenPunctToCharMap { get; }
    public FrozenDictionary<char, char[]> MobileTopRowDigitMap { get; }
    public FrozenDictionary<char, char> ShiftDigitToPunctMap { get; }
    public FrozenDictionary<char, char> ShiftPunctToDigitMap { get; }
    public FrozenDictionary<string, string> HtmlEntityMap { get; }
    public FrozenDictionary<char, OcrDigitReplacement> OcrDigitMap { get; }
    public IReadOnlyList<char> AmbiguousOneReplacements { get; }
    public FrozenSet<string> LatinExclusionWords { get; }

    internal static Result<ArtifactsProfile> FromDto(ArtifactsAssetDto dto)
    {
        if (dto.MinUnconditionalLayoutLength < 2 || dto.MinContextualLayoutLength < 2)
            return EngineErrors.InvalidAssetSchema("artifacts.json", "Layout length thresholds must be at least 2.");

        Result<FrozenDictionary<char, char>> homoglyphs = ParseSingleCharMap(dto.HomoglyphMap, "homoglyph");
        if (homoglyphs.IsFailure)
            return homoglyphs.ToFailure<ArtifactsProfile>();

        Result<FrozenDictionary<char, char>> layout = ParseSingleCharMap(dto.LayoutMap, "layout");
        if (layout.IsFailure)
            return layout.ToFailure<ArtifactsProfile>();

        Result<FrozenDictionary<char, char>> jcukenPunct = ParseSingleCharMap(dto.JcukenPunctToCharMap, "JCUKEN punct");
        if (jcukenPunct.IsFailure)
            return jcukenPunct.ToFailure<ArtifactsProfile>();

        Result<FrozenDictionary<char, char>> shiftDigitToPunct = ParseSingleCharMap(dto.ShiftDigitToPunctMap, "shift digit-to-punct");
        if (shiftDigitToPunct.IsFailure)
            return shiftDigitToPunct.ToFailure<ArtifactsProfile>();

        Result<FrozenDictionary<char, char>> shiftPunctToDigit = ParseSingleCharMap(dto.ShiftPunctToDigitMap, "shift punct-to-digit");
        if (shiftPunctToDigit.IsFailure)
            return shiftPunctToDigit.ToFailure<ArtifactsProfile>();

        var ruMap = new Dictionary<char, string[]>(dto.RuToUkMap.Count);
        foreach ((string key, List<string> values) in dto.RuToUkMap)
        {
            if (key.Length != 1 || values.Count == 0)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid RU-to-UK mapping for '{key}'.");

            ruMap[key[0]] = [.. values];
        }

        var mobileMap = new Dictionary<char, char[]>(dto.MobileTopRowDigitMap.Count);
        foreach ((string key, List<string> values) in dto.MobileTopRowDigitMap)
        {
            if (key.Length != 1 || values.Count == 0)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid mobile digit mapping for '{key}'.");

            var chars = new char[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i].Length != 1)
                    return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid mobile digit target '{values[i]}'.");

                chars[i] = values[i][0];
            }

            mobileMap[key[0]] = chars;
        }

        var ocrDigits = new Dictionary<char, OcrDigitReplacement>(dto.OcrDigitMap.Count);
        foreach ((string key, OcrDigitReplacementDto val) in dto.OcrDigitMap)
        {
            if (key.Length != 1 || val.Lower.Length != 1 || val.Upper.Length != 1)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid OCR digit mapping for '{key}'.");

            ocrDigits[key[0]] = new OcrDigitReplacement(val.Lower[0], val.Upper[0]);
        }

        var oneReplacements = new List<char>(dto.AmbiguousOneReplacements.Count);
        foreach (string item in dto.AmbiguousOneReplacements)
        {
            if (item.Length != 1)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid single-char replacement '{item}'.");

            oneReplacements.Add(item[0]);
        }

        return Result<ArtifactsProfile>.Ok(new ArtifactsProfile(
            dto.MinUnconditionalLayoutLength,
            dto.MinContextualLayoutLength,
            homoglyphs.Value,
            layout.Value,
            dto.TwoLetterLayoutTargets.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            ruMap.ToFrozenDictionary(),
            dto.RuSentenceGuardWords.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            jcukenPunct.Value,
            mobileMap.ToFrozenDictionary(),
            shiftDigitToPunct.Value,
            shiftPunctToDigit.Value,
            dto.HtmlEntityMap.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            ocrDigits.ToFrozenDictionary(),
            oneReplacements.ToArray(),
            dto.LatinExclusionWords.ToFrozenSet(StringComparer.OrdinalIgnoreCase)));
    }

    private static Result<FrozenDictionary<char, char>> ParseSingleCharMap(Dictionary<string, string> raw, string kind)
    {
        var map = new Dictionary<char, char>(raw.Count);
        foreach ((string key, string val) in raw)
        {
            if (key.Length != 1 || val.Length != 1)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid {kind} pair '{key}' -> '{val}'.");

            map[key[0]] = val[0];
        }

        return Result<FrozenDictionary<char, char>>.Ok(map.ToFrozenDictionary());
    }
}

public sealed class RealWordRulesProfile
{
    private RealWordRulesProfile(
        RealWordDetectionOptions detectionOptions,
        FrozenDictionary<string, string> unconditionalSplitMerges,
        FrozenDictionary<string, string> russianAutocorrectOverrides)
    {
        DetectionOptions = detectionOptions;
        UnconditionalSplitMerges = unconditionalSplitMerges;
        RussianAutocorrectOverrides = russianAutocorrectOverrides;
    }

    public static RealWordRulesProfile Empty { get; } = new(
        new RealWordDetectionOptions(),
        FrozenDictionary<string, string>.Empty,
        FrozenDictionary<string, string>.Empty);

    public RealWordDetectionOptions DetectionOptions { get; }
    public FrozenDictionary<string, string> UnconditionalSplitMerges { get; }
    public FrozenDictionary<string, string> RussianAutocorrectOverrides { get; }

    internal static Result<RealWordRulesProfile> FromDto(RealWordRulesAssetDto dto)
    {
        if (!float.IsFinite(dto.EnergyMarginThreshold) || dto.EnergyMarginThreshold <= 0f ||
            !float.IsFinite(dto.RareWordEnergyMarginThreshold) || dto.RareWordEnergyMarginThreshold <= 0f ||
            !float.IsFinite(dto.MaxBiomechanicalDistance) || dto.MaxBiomechanicalDistance <= 0f ||
            dto.MinSentenceWordCount < 1)
        {
            return EngineErrors.InvalidAssetSchema("real_word_rules.json", "Real-word thresholds must be finite and positive.");
        }

        var merges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string val) in dto.UnconditionalSplitMerges)
        {
            if (!string.IsNullOrWhiteSpace(key) &&
                !string.IsNullOrWhiteSpace(val) &&
                !string.Equals(key.Trim(), val.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                merges[key.Trim()] = val.Trim();
            }
        }

        var ruOverrides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string key, string val) in dto.RussianAutocorrectOverrides)
        {
            if (!string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(val))
                ruOverrides[key.Trim()] = val.Trim();
        }

        var options = new RealWordDetectionOptions(
            dto.EnergyMarginThreshold,
            dto.RareWordEnergyMarginThreshold,
            dto.MaxBiomechanicalDistance,
            dto.MinTrigramScore,
            dto.MinLeftBigramScore,
            dto.MinRightBigramScore,
            dto.MinSentenceWordCount);

        return Result<RealWordRulesProfile>.Ok(new RealWordRulesProfile(
            options,
            merges.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            ruOverrides.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)));
    }
}

public sealed class NumbersUnitsProfile
{
    private NumbersUnitsProfile(
        FrozenDictionary<char, char> cyrillicToLatinRoman,
        FrozenSet<char> validLatinRomanChars,
        FrozenSet<string> romanContextKeywords,
        FrozenDictionary<string, string> endingFixes,
        FrozenSet<string> validShortEndings,
        FrozenSet<string> alphanumericUnitExceptions)
    {
        CyrillicToLatinRoman = cyrillicToLatinRoman;
        ValidLatinRomanChars = validLatinRomanChars;
        RomanContextKeywords = romanContextKeywords;
        EndingFixes = endingFixes;
        ValidShortEndings = validShortEndings;
        AlphanumericUnitExceptions = alphanumericUnitExceptions;
    }

    public FrozenDictionary<char, char> CyrillicToLatinRoman { get; }
    public FrozenSet<char> ValidLatinRomanChars { get; }
    public FrozenSet<string> RomanContextKeywords { get; }
    public FrozenDictionary<string, string> EndingFixes { get; }
    public FrozenSet<string> ValidShortEndings { get; }
    public FrozenSet<string> AlphanumericUnitExceptions { get; }

    internal static Result<NumbersUnitsProfile> FromDto(NumbersUnitsAssetDto dto)
    {
        var romanMap = new Dictionary<char, char>(dto.CyrillicToLatinRoman.Count);
        foreach ((string key, string val) in dto.CyrillicToLatinRoman)
        {
            if (key.Length != 1 || val.Length != 1)
                return EngineErrors.InvalidAssetSchema("numbers_units.json", $"Invalid Roman map '{key}' -> '{val}'.");

            romanMap[key[0]] = val[0];
        }

        var romanChars = new HashSet<char>(dto.ValidLatinRomanChars.Count);
        foreach (string item in dto.ValidLatinRomanChars)
        {
            if (item.Length != 1)
                return EngineErrors.InvalidAssetSchema("numbers_units.json", $"Invalid Latin Roman char '{item}'.");

            romanChars.Add(item[0]);
        }

        return Result<NumbersUnitsProfile>.Ok(new NumbersUnitsProfile(
            romanMap.ToFrozenDictionary(),
            romanChars.ToFrozenSet(),
            dto.RomanContextKeywords.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.EndingFixes.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            dto.ValidShortEndings.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.AlphanumericUnitExceptions.ToFrozenSet(StringComparer.OrdinalIgnoreCase)));
    }
}

public sealed record PronounSubjectInfo(
    string Form,
    GrammarPerson Person,
    GrammarNumber Number,
    GrammarGender Gender,
    GrammarCase Case);

public sealed record GenderedNumeralGroup(
    string Masculine,
    string Feminine,
    string Neuter)
{
    public string ResolveForGender(GrammarGender gender) =>
        gender switch
        {
            GrammarGender.Feminine => Feminine,
            GrammarGender.Neuter => Neuter,
            _ => Masculine
        };
}

public sealed record MorphosyntaxRepairThresholds(
    byte MinOriginalBigramToSuppress = 45,
    byte MinRepairBigramSupport = 15,
    int MaxEditDistanceForRealWordRepair = 4,
    bool EnableSubjectVerbAgreement = true);

public sealed record NumeralExpectation(
    PartOfSpeech ExpectedPos,
    GrammarCase[] Cases,
    GrammarNumber Number,
    IReadOnlyList<GrammarGender>? AllowedGenders = null,
    bool IsPaucal = false,
    bool IsQuantifier = false,
    bool RequiresStrictAgreement = true)
{
    public IReadOnlyList<GrammarGender> EffectiveAllowedGenders => AllowedGenders ?? [];
}

public sealed class MorphologyAgreementProfile
{
    private MorphologyAgreementProfile(
        int maxExpandedFormsPerLemma,
        float caseMatchBonus,
        float caseMismatchPenalty,
        float uninflectedPenalty,
        float genderMatchBonus,
        float genderMismatchPenalty,
        float numberMatchBonus,
        float numberMismatchPenalty,
        float posMismatchPenalty,
        float animacyMatchBonus,
        float animacyMismatchPenalty,
        float personMatchBonus,
        float personMismatchPenalty,
        float infinitiveMatchBonus,
        float infinitiveMismatchPenalty,
        FrozenDictionary<string, GrammarCase[]> prepositionCases,
        FrozenSet<string> strictSingleCasePrepositions,
        FrozenDictionary<string, NumeralExpectation> numeralAgreements,
        FrozenDictionary<string, GenderedNumeralGroup> genderedNumeralLookup,
        FrozenSet<string> infinitiveGoverningPredicates,
        FrozenSet<string> strictInfinitivePredicates,
        FrozenDictionary<string, PronounSubjectInfo> personalPronouns,
        FrozenSet<string> pronounForms,
        FrozenSet<string> copularVerbLemmas,
        FrozenSet<string> relativePronominalAdjLemmas,
        FrozenSet<string> degreeAdverbs,
        FrozenSet<string> clauseBoundaryConjunctions,
        FrozenSet<string> coordinatingConjunctions,
        FrozenSet<string> interveningParticles,
        MorphosyntaxRepairThresholds repairThresholds)
    {
        MaxExpandedFormsPerLemma = maxExpandedFormsPerLemma;
        CaseMatchBonus = caseMatchBonus;
        CaseMismatchPenalty = caseMismatchPenalty;
        UninflectedPenalty = uninflectedPenalty;
        GenderMatchBonus = genderMatchBonus;
        GenderMismatchPenalty = genderMismatchPenalty;
        NumberMatchBonus = numberMatchBonus;
        NumberMismatchPenalty = numberMismatchPenalty;
        PosMismatchPenalty = posMismatchPenalty;
        AnimacyMatchBonus = animacyMatchBonus;
        AnimacyMismatchPenalty = animacyMismatchPenalty;
        PersonMatchBonus = personMatchBonus;
        PersonMismatchPenalty = personMismatchPenalty;
        InfinitiveMatchBonus = infinitiveMatchBonus;
        InfinitiveMismatchPenalty = infinitiveMismatchPenalty;
        PrepositionCases = prepositionCases;
        StrictSingleCasePrepositions = strictSingleCasePrepositions;
        NumeralAgreements = numeralAgreements;
        GenderedNumeralLookup = genderedNumeralLookup;
        InfinitiveGoverningPredicates = infinitiveGoverningPredicates;
        StrictInfinitivePredicates = strictInfinitivePredicates;
        PersonalPronouns = personalPronouns;
        PronounForms = pronounForms;
        CopularVerbLemmas = copularVerbLemmas;
        RelativePronominalAdjLemmas = relativePronominalAdjLemmas;
        DegreeAdverbs = degreeAdverbs;
        ClauseBoundaryConjunctions = clauseBoundaryConjunctions;
        CoordinatingConjunctions = coordinatingConjunctions;
        InterveningParticles = interveningParticles;
        RepairThresholds = repairThresholds;
    }

    public int MaxExpandedFormsPerLemma { get; }
    public float CaseMatchBonus { get; }
    public float CaseMismatchPenalty { get; }
    public float UninflectedPenalty { get; }
    public float GenderMatchBonus { get; }
    public float GenderMismatchPenalty { get; }
    public float NumberMatchBonus { get; }
    public float NumberMismatchPenalty { get; }
    public float PosMismatchPenalty { get; }
    public float AnimacyMatchBonus { get; }
    public float AnimacyMismatchPenalty { get; }
    public float PersonMatchBonus { get; }
    public float PersonMismatchPenalty { get; }
    public float InfinitiveMatchBonus { get; }
    public float InfinitiveMismatchPenalty { get; }
    public FrozenDictionary<string, GrammarCase[]> PrepositionCases { get; }
    public FrozenSet<string> StrictSingleCasePrepositions { get; }
    public FrozenDictionary<string, NumeralExpectation> NumeralAgreements { get; }
    public FrozenDictionary<string, GenderedNumeralGroup> GenderedNumeralLookup { get; }
    public FrozenSet<string> InfinitiveGoverningPredicates { get; }
    public FrozenSet<string> StrictInfinitivePredicates { get; }
    public FrozenDictionary<string, PronounSubjectInfo> PersonalPronouns { get; }
    public FrozenSet<string> PronounForms { get; }
    public FrozenSet<string> CopularVerbLemmas { get; }
    public FrozenSet<string> RelativePronominalAdjLemmas { get; }
    public FrozenSet<string> DegreeAdverbs { get; }
    public FrozenSet<string> ClauseBoundaryConjunctions { get; }
    public FrozenSet<string> CoordinatingConjunctions { get; }
    public FrozenSet<string> InterveningParticles { get; }
    public MorphosyntaxRepairThresholds RepairThresholds { get; }

    internal static Result<MorphologyAgreementProfile> FromDto(MorphologyAgreementAssetDto dto)
    {
        if (dto.MaxExpandedFormsPerLemma < 1)
            return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "MaxExpandedFormsPerLemma must be >= 1.");

        RepairThresholdsDto thresholdsDto = dto.RepairThresholds ?? new RepairThresholdsDto();
        if (thresholdsDto.MaxEditDistanceForRealWordRepair < 1)
            return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "MaxEditDistanceForRealWordRepair must be >= 1.");

        var prepDict = new Dictionary<string, GrammarCase[]>(StringComparer.OrdinalIgnoreCase);
        var strictPreps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (PrepositionCaseRuleDto rule in dto.PrepositionCases)
        {
            if (string.IsNullOrWhiteSpace(rule.Preposition) || rule.Cases.Count == 0)
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Preposition rule must have preposition and cases.");

            string key = rule.Preposition.Trim();
            prepDict[key] = [.. rule.Cases];

            bool isStrict = rule.IsStrictSingleCase ?? (rule.Cases.Count == 1);
            if (isStrict)
                strictPreps.Add(key);
        }

        var numDict = new Dictionary<string, NumeralExpectation>(StringComparer.OrdinalIgnoreCase);
        foreach (NumeralAgreementRuleDto rule in dto.NumeralAgreements)
        {
            if (rule.Numerals.Count == 0 || rule.Cases.Count == 0)
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Numeral agreement rule cannot be empty.");

            GrammarGender[] allowedGenders = rule.AllowedGenders is { Count: > 0 } ? [.. rule.AllowedGenders] : [];
            var expectation = new NumeralExpectation(
                rule.ExpectedPos,
                [.. rule.Cases],
                rule.Number,
                allowedGenders,
                rule.IsPaucal,
                rule.IsQuantifier,
                rule.RequiresStrictAgreement);

            foreach (string numeral in rule.Numerals)
                numDict[numeral] = expectation;
        }

        var genderedMap = new Dictionary<string, GenderedNumeralGroup>(StringComparer.OrdinalIgnoreCase);
        foreach (GenderedNumeralGroupDto groupDto in dto.GenderedNumeralGroups)
        {
            if (string.IsNullOrWhiteSpace(groupDto.Masculine) ||
                string.IsNullOrWhiteSpace(groupDto.Feminine) ||
                string.IsNullOrWhiteSpace(groupDto.Neuter))
            {
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Gendered numeral group must specify masculine, feminine, and neuter forms.");
            }

            var group = new GenderedNumeralGroup(groupDto.Masculine.Trim(), groupDto.Feminine.Trim(), groupDto.Neuter.Trim());
            genderedMap[group.Masculine] = group;
            genderedMap[group.Feminine] = group;
            genderedMap[group.Neuter] = group;
        }

        var personalPronouns = new Dictionary<string, PronounSubjectInfo>(StringComparer.OrdinalIgnoreCase);
        foreach (PersonalPronounRuleDto pronDto in dto.PersonalPronouns)
        {
            if (string.IsNullOrWhiteSpace(pronDto.Form))
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Personal pronoun rule must specify a non-empty form.");

            string form = pronDto.Form.Trim();
            personalPronouns[form] = new PronounSubjectInfo(form, pronDto.Person, pronDto.Number, pronDto.Gender, pronDto.Case);
        }

        var thresholds = new MorphosyntaxRepairThresholds(
            thresholdsDto.MinOriginalBigramToSuppress,
            thresholdsDto.MinRepairBigramSupport,
            thresholdsDto.MaxEditDistanceForRealWordRepair,
            thresholdsDto.EnableSubjectVerbAgreement);

        return Result<MorphologyAgreementProfile>.Ok(new MorphologyAgreementProfile(
            dto.MaxExpandedFormsPerLemma,
            dto.CaseMatchBonus,
            dto.CaseMismatchPenalty,
            dto.UninflectedPenalty,
            dto.GenderMatchBonus,
            dto.GenderMismatchPenalty,
            dto.NumberMatchBonus,
            dto.NumberMismatchPenalty,
            dto.PosMismatchPenalty,
            dto.AnimacyMatchBonus,
            dto.AnimacyMismatchPenalty,
            dto.PersonMatchBonus,
            dto.PersonMismatchPenalty,
            dto.InfinitiveMatchBonus,
            dto.InfinitiveMismatchPenalty,
            prepDict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            strictPreps.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            numDict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            genderedMap.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            dto.InfinitiveGoverningPredicates.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.StrictInfinitivePredicates.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            personalPronouns.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            dto.PronounForms.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.CopularVerbLemmas.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.RelativePronominalAdjLemmas.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.DegreeAdverbs.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.ClauseBoundaryConjunctions.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.CoordinatingConjunctions.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.InterveningParticles.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            thresholds));
    }
}

internal static class PenaltyMatrixAssetMapper
{
    public static Result<PenaltyMatrixDefinition> ToDefinition(PenaltyMatrixAssetDto dto)
    {
        var alphabet = new List<char>(dto.Alphabet.Count);
        foreach (string item in dto.Alphabet)
        {
            if (item.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid alphabet symbol '{item}'.");

            alphabet.Add(item[0]);
        }

        var aliases = new Dictionary<char, char>(dto.CharAliases.Count);
        foreach ((string alias, string target) in dto.CharAliases)
        {
            if (alias.Length != 1 || target.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid alias '{alias}' -> '{target}'.");

            aliases[alias[0]] = target[0];
        }

        var vowels = new HashSet<char>(dto.Vowels.Count);
        foreach (string v in dto.Vowels)
        {
            if (v.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid vowel '{v}'.");

            vowels.Add(v[0]);
        }

        Result<List<(char First, char Second)>> phoneticPairsResult = ParseCharPairs(dto.PhoneticPairs, "Phonetic pairs");
        if (phoneticPairsResult.IsFailure)
            return phoneticPairsResult.ToFailure<PenaltyMatrixDefinition>();

        Result<List<(char First, char Second)>> crossOsPairsResult = ParseCharPairs(dto.CrossOsDiacriticPairs, "Cross-OS diacritic pairs");
        if (crossOsPairsResult.IsFailure)
            return crossOsPairsResult.ToFailure<PenaltyMatrixDefinition>();

        var insertionOverrides = new Dictionary<char, float>(dto.InsertionCostOverrides.Count);
        foreach ((string ch, float cost) in dto.InsertionCostOverrides)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid insertion key '{ch}'.");

            insertionOverrides[ch[0]] = cost;
        }

        var deletionOverrides = new Dictionary<char, float>(dto.DeletionCostOverrides.Count);
        foreach ((string ch, float cost) in dto.DeletionCostOverrides)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid deletion key '{ch}'.");

            deletionOverrides[ch[0]] = cost;
        }

        var coordinates = new Dictionary<char, (float X, float Y)>(dto.KeyboardCoordinates.Count);
        foreach ((string ch, KeyboardCoordDto coord) in dto.KeyboardCoordinates)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid coordinate key '{ch}'.");

            coordinates[ch[0]] = (coord.X, coord.Y);
        }

        Dictionary<char, KeyboardKeyGeometry>? geometries = null;
        if (dto.KeyBiomechanics.Count > 0)
        {
            geometries = new Dictionary<char, KeyboardKeyGeometry>(dto.KeyBiomechanics.Count);
            foreach ((string ch, KeyboardBiomechanicsDto bio) in dto.KeyBiomechanics)
            {
                if (ch.Length != 1)
                    return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid biomechanics key '{ch}'.");

                if (!coordinates.TryGetValue(ch[0], out (float X, float Y) coord))
                    return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Biomechanics key '{ch}' has no keyboard coordinate.");

                bool isRightHand;
                if (string.Equals(bio.Hand, "R", StringComparison.OrdinalIgnoreCase))
                    isRightHand = true;
                else if (string.Equals(bio.Hand, "L", StringComparison.OrdinalIgnoreCase))
                    isRightHand = false;
                else
                    return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid hand '{bio.Hand}' for key '{ch}'.");

                if (bio.Finger > 7 && bio.Finger != KeyboardKeyGeometry.UnassignedFinger)
                    return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid finger ID {bio.Finger} for key '{ch}'.");

                char mirrorChar = '\0';
                if (!string.IsNullOrEmpty(bio.Mirror))
                {
                    if (bio.Mirror.Length != 1)
                        return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid mirror key '{bio.Mirror}' for key '{ch}'.");

                    mirrorChar = bio.Mirror[0];
                }

                geometries[ch[0]] = new KeyboardKeyGeometry(coord.X, coord.Y, isRightHand, bio.Finger, mirrorChar);
            }
        }

        return Result<PenaltyMatrixDefinition>.Ok(new PenaltyMatrixDefinition
        {
            Alphabet = alphabet,
            CharAliases = aliases,
            Vowels = vowels,
            PhoneticPairs = phoneticPairsResult.Value,
            CrossOsDiacriticPairs = crossOsPairsResult.Value,
            CrossOsDiacriticPairCost = dto.CrossOsDiacriticPairCost,
            InsertionCostOverrides = insertionOverrides,
            DeletionCostOverrides = deletionOverrides,
            KeyboardCoordinates = coordinates,
            KeyGeometries = geometries,
            MaxKeyboardDistance = dto.MaxKeyboardDistance,
            PhoneticPairCost = dto.PhoneticPairCost,
            MinKeyboardSubstitutionCost = dto.MinKeyboardSubstitutionCost,
            KeyboardDistanceWeight = dto.KeyboardDistanceWeight,
            NonNeighborSubstitutionPenalty = dto.NonNeighborSubstitutionPenalty,
            DefaultUnknownCharSubstitutionCost = dto.DefaultUnknownCharSubstitutionCost,
            VowelInsertionCost = dto.VowelInsertionCost,
            ConsonantInsertionCost = dto.ConsonantInsertionCost,
            DefaultDeletionCost = dto.DefaultDeletionCost,
            StartPositionMultiplier = dto.StartPositionMultiplier,
            EndPositionMultiplier = dto.EndPositionMultiplier,
            EndPositionWindowLength = dto.EndPositionWindowLength,
            AnisotropicSigmaX = dto.AnisotropicSigmaX,
            AnisotropicSigmaY = dto.AnisotropicSigmaY,
            SameFingerMultiplier = dto.SameFingerMultiplier,
            SameHandMultiplier = dto.SameHandMultiplier,
            CrossHandMultiplier = dto.CrossHandMultiplier,
            MirrorHandSubstitutionCost = dto.MirrorHandSubstitutionCost,
            NeighborRadius = dto.NeighborRadius
        });
    }

    private static Result<List<(char First, char Second)>> ParseCharPairs(List<List<string>> rawPairs, string label)
    {
        var result = new List<(char First, char Second)>(rawPairs.Count);
        foreach (List<string> pair in rawPairs)
        {
            if (pair.Count != 2 || pair[0].Length != 1 || pair[1].Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"{label} must contain two single-char strings.");

            result.Add((pair[0][0], pair[1][0]));
        }

        return Result<List<(char First, char Second)>>.Ok(result);
    }
}
