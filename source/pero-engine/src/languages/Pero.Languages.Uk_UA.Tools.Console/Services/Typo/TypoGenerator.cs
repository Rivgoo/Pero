using Pero.Core.Lexicon;
using Pero.Languages.Uk_UA.Components.Lexing;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class TypoGenerator
{
    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon;
    private readonly ITypoStrategy[] _legacyStrategies;
    private readonly IClassifiedTypoStrategy[] _extendedStrategies;
    private readonly Random _random;

    public TypoGenerator(IMorphologicalLexicon<UkMorphologyTag> lexicon, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);

        _lexicon = lexicon;
        _random = random ?? Random.Shared;

        _legacyStrategies =
        [
            new PhoneticVowelStrategy(),
            new PhoneticConsonantStrategy(),
            new GeminationStrategy(),
            new SimplificationStrategy(),
            new ApostropheStrategy(),
            new SoftSignStrategy(),
            new PrefixStrategy(),
            new ForeignWordStrategy(),
            new SurzhykSuffixStrategy(),
            new KeyboardTypoStrategy(),
            new HomoglyphStrategy()
        ];

        _extendedStrategies =
        [
            new ElongationStrategy(),
            new AnagramPermutationStrategy(),
            new HandShiftStrategy(),
            new FatFingerChordStrategy(),
            new DittographyHaplographyStrategy(),
            new CrossOsDiacriticStrategy(),
            new RussianLayoutIntrusionStrategy(),
            new WrongLayoutEnToUkStrategy(),
            new JcukenPunctuationSlipStrategy(),
            new MobileDigitIntrusionStrategy(),
            new MojibakeStrategy(),
            new LatynkaTransliterationStrategy(),
            new InvertedAndStickyCaseTypoStrategy(),
            new ChainedCompoundTypoStrategy(),
            new MobileEdgeNoiseStrategy()
        ];
    }

    public int LegacyStrategyCount => _legacyStrategies.Length;
    public int ExtendedStrategyCount => _extendedStrategies.Length;
    public int TotalStrategyCount => _legacyStrategies.Length + _extendedStrategies.Length;

    public (string Typo, string Type)? Generate(string word)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 4)
            return null;

        Span<int> order = stackalloc int[_legacyStrategies.Length];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;

        _random.Shuffle(order);

        foreach (int index in order)
        {
            ITypoStrategy strategy = _legacyStrategies[index];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (strategy.TryGenerate(word, _random, out string typo, out string category) && IsInvalidWord(typo))
                    return (typo, category);
            }
        }

        return null;
    }

    public ClassifiedTypoResult? GenerateForBucket(string word, int bucketIndex)
    {
        if (bucketIndex < 0)
            return null;

        return bucketIndex < _legacyStrategies.Length
            ? GenerateForLegacyStrategy(word, bucketIndex)
            : GenerateForExtendedStrategy(word, bucketIndex - _legacyStrategies.Length);
    }

    public ClassifiedTypoResult? GenerateForExtendedStrategy(string word, int extendedStrategyIndex)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 4 ||
            (uint)extendedStrategyIndex >= (uint)_extendedStrategies.Length)
        {
            return null;
        }

        IClassifiedTypoStrategy strategy = _extendedStrategies[extendedStrategyIndex];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (strategy.TryGenerateClassified(word, _random, out ClassifiedTypoResult result) && IsInvalidWord(result.Typo))
                return result;
        }

        return null;
    }

    public ClassifiedTypoResult? GenerateForLegacyStrategy(string word, int legacyStrategyIndex)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 4 ||
            (uint)legacyStrategyIndex >= (uint)_legacyStrategies.Length)
        {
            return null;
        }

        ITypoStrategy strategy = _legacyStrategies[legacyStrategyIndex];
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (strategy.TryGenerate(word, _random, out string typo, out string category) && IsInvalidWord(typo))
            {
                (string classId, string domain, string ruleId) = MapLegacyCategory(category);
                return new ClassifiedTypoResult(typo, classId, domain, category, ruleId);
            }
        }

        return null;
    }

    private bool IsInvalidWord(string typo) =>
        !_lexicon.Contains(typo.ToLower(UkrainianLexer.UkCulture).AsSpan());

    private static (string ClassId, string Domain, string RuleId) MapLegacyCategory(string category) =>
        category switch
        {
            "Transposition" => ("TYP-B01", "B", "UK_UA_SPELLING_ERROR"),
            "Omission" => ("TYP-A01", "A", "UK_UA_SPELLING_ERROR"),
            "Double Strike" => ("TYP-A11", "A", "UK_UA_SPELLING_ERROR"),
            "Keyboard Neighbor Substitution" => ("TYP-A05", "A", "UK_UA_SPELLING_ERROR"),
            "Phonetic Vowel Substitution" => ("TYP-C01", "C", "UK_UA_SPELLING_ERROR"),
            "Phonetic Consonant Assimilation/Dissimilation" => ("TYP-C05", "C", "UK_UA_SPELLING_ERROR"),
            "Loss of Gemination" => ("TYP-C08", "C", "UK_UA_SPELLING_ERROR"),
            "Hypercorrection (False Gemination)" => ("TYP-C09", "C", "UK_UA_SPELLING_ERROR"),
            "Consonant Simplification Error" => ("TYP-C06", "C", "UK_UA_SPELLING_ERROR"),
            "Omission of Apostrophe" => ("TYP-A20", "A", "UK_UA_SPELLING_ERROR"),
            "Hypercorrection (False Apostrophe)" => ("TYP-C12", "C", "UK_UA_SPELLING_ERROR"),
            "Omission of Soft Sign" => ("TYP-C10", "C", "UK_UA_SPELLING_ERROR"),
            "Hypercorrection (False Soft Sign)" => ("TYP-C11", "C", "UK_UA_SPELLING_ERROR"),
            "Prefix З/С Rule Violation" => ("TYP-C13", "C", "UK_UA_SPELLING_ERROR"),
            "Prefix Пре/При Substitution" => ("TYP-C15", "C", "UK_UA_SPELLING_ERROR"),
            "Prefix Роз/Рос Surzhyk" => ("TYP-C14", "C", "UK_UA_SPELLING_ERROR"),
            "Prefix Без/Бес Surzhyk" => ("TYP-C14", "C", "UK_UA_SPELLING_ERROR"),
            "Rule of Nine Violation (Foreign Words)" => ("TYP-C04", "C", "UK_UA_SPELLING_ERROR"),
            "Morphological Surzhyk Suffix" => ("TYP-C17", "C", "UK_UA_SPELLING_ERROR"),
            "Homoglyph (Cyrillic-Latin mix)" => ("TYP-F05", "F", "UK_UA_ARTIFACT_HOMOGLYPH"),
            _ => ("TYP-A08", "A", "UK_UA_SPELLING_ERROR")
        };
}
