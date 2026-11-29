using System.Buffers;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class SoftSignStrategy : ITypoStrategy
{
    private static readonly SearchValues<char> _softConsonants = SearchValues.Create("дтзсцлнр");

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        int softSignIdx = word.IndexOf('ь');
        if (softSignIdx != -1)
        {
            typo = word.Remove(softSignIdx, 1);
            category = "Omission of Soft Sign";
            return true;
        }

        var candidates = new List<int>();
        for (int i = 0; i < word.Length; i++)
        {
            if (_softConsonants.Contains(word[i]) && (i == word.Length - 1 || word[i + 1] != 'ь'))
                candidates.Add(i + 1);
        }

        if (candidates.Count > 0)
        {
            int idx = candidates[random.Next(candidates.Count)];
            typo = word.Insert(idx, "ь");
            category = "Hypercorrection (False Soft Sign)";
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
