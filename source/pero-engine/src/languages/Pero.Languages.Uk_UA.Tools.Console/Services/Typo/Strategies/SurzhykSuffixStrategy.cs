namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class SurzhykSuffixStrategy : ITypoStrategy
{
    private static readonly (string Expected, string Replacement)[] _suffixPairs =
    [
        ("ник", "щик"),
        ("яр", "чик"),
        ("юва", "ірова"),
        ("ува", "ірова"),
        ("ов", "ев"),
        ("ев", "ов"),
        ("ив", "ев")
    ];

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        Span<int> indices = stackalloc int[_suffixPairs.Length];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = i;

        random.Shuffle(indices);

        foreach (int idx in indices)
        {
            (string expected, string replacement) = _suffixPairs[idx];
            if (word.Contains(expected, StringComparison.Ordinal))
            {
                typo = word.Replace(expected, replacement, StringComparison.Ordinal);
                category = "Morphological Surzhyk Suffix";
                return true;
            }
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
