using System.Buffers;
using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class ForeignWordStrategy : ITypoStrategy
{
    private static readonly SearchValues<char> _ruleOfNine = SearchValues.Create("дтзсцчшжр");

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        var possibilities = new List<(int Index, char Replacement)>();

        for (int i = 0; i < word.Length - 1; i++)
        {
            if (_ruleOfNine.Contains(word[i]))
            {
                if (word[i + 1] == 'и')
                    possibilities.Add((i + 1, 'і'));
                else if (word[i + 1] == 'і')
                    possibilities.Add((i + 1, 'и'));
            }
        }

        if (possibilities.Count > 0)
        {
            (int index, char replacement) = possibilities[random.Next(possibilities.Count)];
            var sb = new StringBuilder(word)
            {
                [index] = replacement
            };
            typo = sb.ToString();
            category = "Rule of Nine Violation (Foreign Words)";
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
