using System.Collections.Frozen;
using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class HomoglyphStrategy : ITypoStrategy
{
    private static readonly FrozenDictionary<char, char> _cyrillicToLatin = new Dictionary<char, char>
    {
        ['а'] = 'a',
        ['о'] = 'o',
        ['е'] = 'e',
        ['і'] = 'i',
        ['р'] = 'p',
        ['с'] = 'c',
        ['х'] = 'x',
        ['у'] = 'y'
    }.ToFrozenDictionary();

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        var possibilities = new List<int>();
        for (int i = 0; i < word.Length; i++)
        {
            if (_cyrillicToLatin.ContainsKey(word[i]))
                possibilities.Add(i);
        }

        if (possibilities.Count == 0)
        {
            typo = string.Empty;
            category = string.Empty;
            return false;
        }

        int idx = possibilities[random.Next(possibilities.Count)];
        var sb = new StringBuilder(word)
        {
            [idx] = _cyrillicToLatin[word[idx]]
        };

        typo = sb.ToString();
        category = "Homoglyph (Cyrillic-Latin mix)";
        return true;
    }
}
