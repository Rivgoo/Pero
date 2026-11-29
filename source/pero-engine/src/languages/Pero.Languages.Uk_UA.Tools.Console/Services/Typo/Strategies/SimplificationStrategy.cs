namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class SimplificationStrategy : ITypoStrategy
{
    private static readonly (string Expected, string Replacement)[] _simplificationPairs =
    [
        ("стн", "сн"), ("сн", "стн"),
        ("стл", "сл"), ("сл", "стл"),
        ("ждн", "жн"), ("жн", "ждн"),
        ("здн", "зн"), ("зн", "здн")
    ];

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        Span<int> indices = stackalloc int[_simplificationPairs.Length];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = i;

        random.Shuffle(indices);

        foreach (int idx in indices)
        {
            (string expected, string replacement) = _simplificationPairs[idx];
            if (word.Contains(expected, StringComparison.Ordinal))
            {
                typo = word.Replace(expected, replacement, StringComparison.Ordinal);
                category = "Consonant Simplification Error";
                return true;
            }
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
