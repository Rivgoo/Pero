using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class PhoneticConsonantStrategy : ITypoStrategy
{
    private static readonly (char Expected, char Replacement)[] _consonantPairs =
    [
        ('д', 'т'), ('т', 'д'),
        ('з', 'с'), ('с', 'з'),
        ('б', 'п'), ('п', 'б'),
        ('г', 'х'), ('х', 'г'),
        ('г', 'ґ'), ('ґ', 'г'),
        ('ж', 'ш'), ('ш', 'ж'),
        ('ж', 'з'), ('з', 'ж'),
        ('ч', 'ц'), ('ц', 'ч')
    ];

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        var possibilities = new List<(int Index, char Replacement)>();

        for (int i = 0; i < word.Length; i++)
        {
            foreach ((char expected, char replacement) in _consonantPairs)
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
        category = "Phonetic Consonant Assimilation/Dissimilation";
        return true;
    }
}
