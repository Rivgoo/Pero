using System.Buffers;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class ApostropheStrategy : ITypoStrategy
{
    private static readonly SearchValues<char> _apostrophes = SearchValues.Create("'’ʼ");
    private static readonly SearchValues<char> _labialsAndR = SearchValues.Create("бпвмфр");
    private static readonly SearchValues<char> _iotatedVowels = SearchValues.Create("яюєї");

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.AsSpan().ContainsAny(_apostrophes))
        {
            typo = word
                .Replace("'", string.Empty, StringComparison.Ordinal)
                .Replace("’", string.Empty, StringComparison.Ordinal)
                .Replace("ʼ", string.Empty, StringComparison.Ordinal);
            category = "Omission of Apostrophe";
            return true;
        }

        var candidates = new List<int>();
        for (int i = 0; i < word.Length - 1; i++)
        {
            if (_labialsAndR.Contains(word[i]) && _iotatedVowels.Contains(word[i + 1]))
                candidates.Add(i + 1);
        }

        if (candidates.Count > 0)
        {
            int idx = candidates[random.Next(candidates.Count)];
            typo = word.Insert(idx, "'");
            category = "Hypercorrection (False Apostrophe)";
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
