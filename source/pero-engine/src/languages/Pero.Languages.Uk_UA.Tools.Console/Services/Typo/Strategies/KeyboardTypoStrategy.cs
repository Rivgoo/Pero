using System.Collections.Frozen;
using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class KeyboardTypoStrategy : ITypoStrategy
{
    private static readonly FrozenDictionary<char, char[]> _neighbors = new Dictionary<char, char[]>
    {
        ['й'] = ['ц', 'ф', 'і'],
        ['ц'] = ['й', 'у', 'в', 'ф', 'і'],
        ['у'] = ['ц', 'к', 'а', 'в'],
        ['к'] = ['у', 'е', 'п', 'а'],
        ['е'] = ['к', 'н', 'р', 'п'],
        ['н'] = ['е', 'г', 'о', 'р'],
        ['г'] = ['н', 'ш', 'л', 'о', 'ґ'],
        ['ш'] = ['г', 'щ', 'д', 'л'],
        ['щ'] = ['ш', 'з', 'ж', 'д'],
        ['з'] = ['щ', 'х', 'є', 'ж'],
        ['х'] = ['з', 'ї', 'є'],
        ['ї'] = ['х', '\'', 'щ'],
        ['ф'] = ['й', 'ц', 'я', 'і'],
        ['і'] = ['ц', 'у', 'ч', 'я', 'ф', 'в'],
        ['в'] = ['у', 'к', 'с', 'ч', 'і', 'а'],
        ['а'] = ['к', 'е', 'м', 'с', 'в', 'п'],
        ['п'] = ['е', 'н', 'и', 'м', 'а', 'р'],
        ['р'] = ['н', 'г', 'т', 'и', 'п', 'о'],
        ['о'] = ['г', 'ш', 'ь', 'т', 'р', 'л'],
        ['л'] = ['ш', 'щ', 'б', 'ь', 'о'],
        ['д'] = ['щ', 'з', 'ю', 'б', 'л'],
        ['ж'] = ['з', 'х', 'ю'],
        ['є'] = ['х', 'ї', 'ж'],
        ['я'] = ['ф', 'і', 'ч'],
        ['ч'] = ['я', 'і', 'в', 'с'],
        ['с'] = ['ч', 'в', 'а', 'м'],
        ['м'] = ['с', 'а', 'п', 'и'],
        ['и'] = ['м', 'п', 'р', 'т'],
        ['т'] = ['и', 'р', 'о', 'ь'],
        ['ь'] = ['т', 'о', 'л', 'б'],
        ['б'] = ['ь', 'л', 'д', 'ю'],
        ['ю'] = ['б', 'д', 'ж']
    }.ToFrozenDictionary();

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 2)
        {
            typo = string.Empty;
            category = string.Empty;
            return false;
        }

        int operation = random.Next(4);
        var sb = new StringBuilder(word);

        switch (operation)
        {
            case 0:
                int swapIdx = random.Next(word.Length - 1);
                (sb[swapIdx], sb[swapIdx + 1]) = (sb[swapIdx + 1], sb[swapIdx]);
                category = "Transposition";
                break;

            case 1:
                sb.Remove(random.Next(1, word.Length), 1);
                category = "Omission";
                break;

            case 2:
                int dupIdx = random.Next(word.Length);
                sb.Insert(dupIdx, word[dupIdx]);
                category = "Double Strike";
                break;

            case 3:
                int neighborIdx = random.Next(word.Length);
                if (_neighbors.TryGetValue(word[neighborIdx], out char[]? adjacent))
                {
                    sb[neighborIdx] = adjacent[random.Next(adjacent.Length)];
                    category = "Keyboard Neighbor Substitution";
                }
                else
                {
                    typo = string.Empty;
                    category = string.Empty;
                    return false;
                }

                break;

            default:
                typo = string.Empty;
                category = string.Empty;
                return false;
        }

        typo = sb.ToString();
        return true;
    }
}
