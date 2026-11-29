using Pero.Core.Lexicon;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo;

public sealed class TypoGenerator
{
    private readonly IMorphologicalLexicon<UkMorphologyTag> _lexicon;
    private readonly ITypoStrategy[] _strategies;
    private readonly Random _random;

    public TypoGenerator(IMorphologicalLexicon<UkMorphologyTag> lexicon, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(lexicon);

        _lexicon = lexicon;
        _random = random ?? Random.Shared;
        _strategies =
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
    }

    public (string Typo, string Type)? Generate(string word)
    {
        if (string.IsNullOrWhiteSpace(word) || word.Length < 4)
            return null;

        Span<int> order = stackalloc int[_strategies.Length];
        for (int i = 0; i < order.Length; i++)
            order[i] = i;

        _random.Shuffle(order);

        foreach (int index in order)
        {
            ITypoStrategy strategy = _strategies[index];
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (strategy.TryGenerate(word, _random, out string typo, out string category) && IsInvalidWord(typo))
                    return (typo, category);
            }
        }

        return null;
    }

    private bool IsInvalidWord(string typo) =>
        !_lexicon.Contains(typo.AsSpan());
}
