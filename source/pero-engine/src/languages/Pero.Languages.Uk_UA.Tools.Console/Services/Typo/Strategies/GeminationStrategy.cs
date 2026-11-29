using System.Buffers;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class GeminationStrategy : ITypoStrategy
{
    private static readonly SearchValues<char> _geminableConsonants = SearchValues.Create("нлтячшжц");
    private static readonly SearchValues<char> _ukrainianVowels = SearchValues.Create("аеєиіоуюя");

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        for (int i = 0; i < word.Length - 1; i++)
        {
            if (word[i] == word[i + 1])
            {
                typo = word.Remove(i, 1);
                category = "Loss of Gemination";
                return true;
            }
        }

        var singlePositions = new List<int>();
        for (int i = 0; i < word.Length - 1; i++)
        {
            if (_geminableConsonants.Contains(word[i]) && _ukrainianVowels.Contains(word[i + 1]))
                singlePositions.Add(i);
        }

        if (singlePositions.Count > 0)
        {
            int idx = singlePositions[random.Next(singlePositions.Count)];
            typo = word.Insert(idx, word[idx].ToString());
            category = "Hypercorrection (False Gemination)";
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
