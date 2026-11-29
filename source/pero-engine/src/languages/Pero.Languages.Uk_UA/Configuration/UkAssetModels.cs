using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Serialization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Engine.Spelling.Penalty;
using Pero.Engine.Spelling.Ranking;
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
    public Dictionary<string, OcrDigitReplacementDto> OcrDigitMap { get; set; } = [];
    public List<string> AmbiguousOneReplacements { get; set; } = [];
    public List<string> LatinExclusionWords { get; set; } = [];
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
}

internal sealed class NumeralAgreementRuleDto
{
    public List<string> Numerals { get; set; } = [];
    public PartOfSpeech ExpectedPos { get; set; }
    public List<GrammarCase> Cases { get; set; } = [];
    public GrammarNumber Number { get; set; }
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
    public List<PrepositionCaseRuleDto> PrepositionCases { get; set; } = [];
    public List<NumeralAgreementRuleDto> NumeralAgreements { get; set; } = [];
}

internal sealed class KeyboardCoordDto
{
    public float X { get; set; }
    public float Y { get; set; }
}

internal sealed class PenaltyMatrixAssetDto
{
    public List<string> Alphabet { get; set; } = [];
    public Dictionary<string, string> CharAliases { get; set; } = [];
    public List<string> Vowels { get; set; } = [];
    public List<List<string>> PhoneticPairs { get; set; } = [];
    public Dictionary<string, float> InsertionCostOverrides { get; set; } = [];
    public Dictionary<string, float> DeletionCostOverrides { get; set; } = [];
    public float MaxKeyboardDistance { get; set; } = 10.5f;
    public float PhoneticPairCost { get; set; } = 0.20f;
    public float MinKeyboardSubstitutionCost { get; set; } = 0.15f;
    public float KeyboardDistanceWeight { get; set; } = 0.85f;
    public float DefaultUnknownCharSubstitutionCost { get; set; } = 1.00f;
    public float VowelInsertionCost { get; set; } = 0.70f;
    public float ConsonantInsertionCost { get; set; } = 0.95f;
    public float DefaultDeletionCost { get; set; } = 0.95f;
    public float StartPositionMultiplier { get; set; } = 1.20f;
    public float EndPositionMultiplier { get; set; } = 0.80f;
    public int EndPositionWindowLength { get; set; } = 2;
    public Dictionary<string, KeyboardCoordDto> KeyboardCoordinates { get; set; } = [];
}

internal sealed class SpellingWeightsDto
{
    public float AlphaEdit { get; set; } = 1.00f;
    public float AlphaUnigram { get; set; } = 0.65f;
    public float AlphaBigram { get; set; } = 0.85f;
    public float AlphaTrigram { get; set; } = 1.25f;
    public float AlphaMorphology { get; set; } = 0.90f;
    public float AlphaSession { get; set; } = 0.80f;
    public float AlphaHeuristic { get; set; } = 0.55f;
    public float MaxUnigramBucket { get; set; } = 31.0f;
    public float MaxNgramByteScore { get; set; } = 255.0f;
}

internal sealed class SpellingScoringAssetDto
{
    public SpellingWeightsDto Weights { get; set; } = new();
    public int MinCandidatesBeforeSymSpell { get; set; } = 3;
    public int MinSplitWordLength { get; set; } = 4;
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

    public SpellingScoringWeights ToWeights() =>
        new()
        {
            AlphaEdit = Weights.AlphaEdit,
            AlphaUnigram = Weights.AlphaUnigram,
            AlphaBigram = Weights.AlphaBigram,
            AlphaTrigram = Weights.AlphaTrigram,
            AlphaMorphology = Weights.AlphaMorphology,
            AlphaSession = Weights.AlphaSession,
            AlphaHeuristic = Weights.AlphaHeuristic,
            MaxUnigramBucket = Weights.MaxUnigramBucket,
            MaxNgramByteScore = Weights.MaxNgramByteScore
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
[JsonSerializable(typeof(NumbersUnitsAssetDto))]
[JsonSerializable(typeof(CapitalizationExceptionsAssetDto))]
[JsonSerializable(typeof(MorphologyAgreementAssetDto))]
[JsonSerializable(typeof(PenaltyMatrixAssetDto))]
[JsonSerializable(typeof(SpellingScoringAssetDto))]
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
        FrozenDictionary<char, OcrDigitReplacement> ocrDigitMap,
        IReadOnlyList<char> ambiguousOneReplacements,
        FrozenSet<string> latinExclusionWords)
    {
        MinUnconditionalLayoutLength = minUnconditionalLayoutLength;
        MinContextualLayoutLength = minContextualLayoutLength;
        HomoglyphMap = homoglyphMap;
        LayoutMap = layoutMap;
        OcrDigitMap = ocrDigitMap;
        AmbiguousOneReplacements = ambiguousOneReplacements;
        LatinExclusionWords = latinExclusionWords;
    }

    public int MinUnconditionalLayoutLength { get; }
    public int MinContextualLayoutLength { get; }
    public FrozenDictionary<char, char> HomoglyphMap { get; }
    public FrozenDictionary<char, char> LayoutMap { get; }
    public FrozenDictionary<char, OcrDigitReplacement> OcrDigitMap { get; }
    public IReadOnlyList<char> AmbiguousOneReplacements { get; }
    public FrozenSet<string> LatinExclusionWords { get; }

    internal static Result<ArtifactsProfile> FromDto(ArtifactsAssetDto dto)
    {
        if (dto.MinUnconditionalLayoutLength < 2 || dto.MinContextualLayoutLength < 2)
            return EngineErrors.InvalidAssetSchema("artifacts.json", "Layout length thresholds must be at least 2.");

        var homoglyphs = new Dictionary<char, char>(dto.HomoglyphMap.Count);
        foreach (var (key, val) in dto.HomoglyphMap)
        {
            if (key.Length != 1 || val.Length != 1)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid homoglyph pair '{key}' -> '{val}'.");

            homoglyphs[key[0]] = val[0];
        }

        var layout = new Dictionary<char, char>(dto.LayoutMap.Count);
        foreach (var (key, val) in dto.LayoutMap)
        {
            if (key.Length != 1 || val.Length != 1)
                return EngineErrors.InvalidAssetSchema("artifacts.json", $"Invalid layout pair '{key}' -> '{val}'.");

            layout[key[0]] = val[0];
        }

        var ocrDigits = new Dictionary<char, OcrDigitReplacement>(dto.OcrDigitMap.Count);
        foreach (var (key, val) in dto.OcrDigitMap)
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
            homoglyphs.ToFrozenDictionary(),
            layout.ToFrozenDictionary(),
            ocrDigits.ToFrozenDictionary(),
            oneReplacements.ToArray(),
            dto.LatinExclusionWords.ToFrozenSet(StringComparer.OrdinalIgnoreCase)));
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
        foreach (var (key, val) in dto.CyrillicToLatinRoman)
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
        FrozenDictionary<string, GrammarCase[]> prepositionCases,
        FrozenDictionary<string, NumeralExpectation> numeralAgreements)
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
        PrepositionCases = prepositionCases;
        NumeralAgreements = numeralAgreements;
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
    public FrozenDictionary<string, GrammarCase[]> PrepositionCases { get; }
    public FrozenDictionary<string, NumeralExpectation> NumeralAgreements { get; }

    internal static Result<MorphologyAgreementProfile> FromDto(MorphologyAgreementAssetDto dto)
    {
        if (dto.MaxExpandedFormsPerLemma < 1)
            return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "MaxExpandedFormsPerLemma must be >= 1.");

        var prepDict = new Dictionary<string, GrammarCase[]>(StringComparer.OrdinalIgnoreCase);
        foreach (PrepositionCaseRuleDto rule in dto.PrepositionCases)
        {
            if (string.IsNullOrWhiteSpace(rule.Preposition) || rule.Cases.Count == 0)
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Preposition rule must have preposition and cases.");

            prepDict[rule.Preposition] = [.. rule.Cases];
        }

        var numDict = new Dictionary<string, NumeralExpectation>(StringComparer.OrdinalIgnoreCase);
        foreach (NumeralAgreementRuleDto rule in dto.NumeralAgreements)
        {
            if (rule.Numerals.Count == 0 || rule.Cases.Count == 0)
                return EngineErrors.InvalidAssetSchema("morphology_agreement.json", "Numeral agreement rule cannot be empty.");

            var expectation = new NumeralExpectation(rule.ExpectedPos, [.. rule.Cases], rule.Number);
            foreach (string numeral in rule.Numerals)
                numDict[numeral] = expectation;
        }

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
            prepDict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase),
            numDict.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase)));
    }
}

public sealed record NumeralExpectation(
    PartOfSpeech ExpectedPos,
    GrammarCase[] Cases,
    GrammarNumber Number);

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
        foreach (var (alias, target) in dto.CharAliases)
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

        var phoneticPairs = new List<(char First, char Second)>(dto.PhoneticPairs.Count);
        foreach (List<string> pair in dto.PhoneticPairs)
        {
            if (pair.Count != 2 || pair[0].Length != 1 || pair[1].Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", "Phonetic pairs must contain two single-char strings.");

            phoneticPairs.Add((pair[0][0], pair[1][0]));
        }

        var insertionOverrides = new Dictionary<char, float>(dto.InsertionCostOverrides.Count);
        foreach (var (ch, cost) in dto.InsertionCostOverrides)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid insertion key '{ch}'.");

            insertionOverrides[ch[0]] = cost;
        }

        var deletionOverrides = new Dictionary<char, float>(dto.DeletionCostOverrides.Count);
        foreach (var (ch, cost) in dto.DeletionCostOverrides)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid deletion key '{ch}'.");

            deletionOverrides[ch[0]] = cost;
        }

        var coordinates = new Dictionary<char, (float X, float Y)>(dto.KeyboardCoordinates.Count);
        foreach (var (ch, coord) in dto.KeyboardCoordinates)
        {
            if (ch.Length != 1)
                return EngineErrors.InvalidAssetSchema("penalty_matrix.json", $"Invalid coordinate key '{ch}'.");

            coordinates[ch[0]] = (coord.X, coord.Y);
        }

        return Result<PenaltyMatrixDefinition>.Ok(new PenaltyMatrixDefinition
        {
            Alphabet = alphabet,
            CharAliases = aliases,
            Vowels = vowels,
            PhoneticPairs = phoneticPairs,
            InsertionCostOverrides = insertionOverrides,
            DeletionCostOverrides = deletionOverrides,
            KeyboardCoordinates = coordinates,
            MaxKeyboardDistance = dto.MaxKeyboardDistance,
            PhoneticPairCost = dto.PhoneticPairCost,
            MinKeyboardSubstitutionCost = dto.MinKeyboardSubstitutionCost,
            KeyboardDistanceWeight = dto.KeyboardDistanceWeight,
            DefaultUnknownCharSubstitutionCost = dto.DefaultUnknownCharSubstitutionCost,
            VowelInsertionCost = dto.VowelInsertionCost,
            ConsonantInsertionCost = dto.ConsonantInsertionCost,
            DefaultDeletionCost = dto.DefaultDeletionCost,
            StartPositionMultiplier = dto.StartPositionMultiplier,
            EndPositionMultiplier = dto.EndPositionMultiplier,
            EndPositionWindowLength = dto.EndPositionWindowLength
        });
    }
}
