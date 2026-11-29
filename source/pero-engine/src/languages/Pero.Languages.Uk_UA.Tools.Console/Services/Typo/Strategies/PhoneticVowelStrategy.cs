using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class PhoneticVowelStrategy : ITypoStrategy
{
    private static readonly (char Expected, char Replacement)[] _vowelPairs =
    [
        ('е', 'и'), ('и', 'е'),
        ('о', 'у'), ('у', 'о'),
        ('о', 'а'), ('а', 'о'),
        ('і', 'и'), ('и', 'і')
    ];

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        var possibilities = new List<(int Index, char Replacement)>();

        for (int i = 1; i < word.Length; i++)
        {
            foreach ((char expected, char replacement) in _vowelPairs)
            {
                if (word[i] == expected)
                    possibilities.Add((i, replacement));
            }
        }

        if (possibilities.Count == 0)
        {
            typo = string.Empty;
            category = string.Empty;
            return false;
        }

        (int index, char chosenReplacement) = possibilities[random.Next(possibilities.Count)];
        var sb = new StringBuilder(word)
        {
            [index] = chosenReplacement
        };

        typo = sb.ToString();
        category = "Phonetic Vowel Substitution";
        return true;
    }
}
