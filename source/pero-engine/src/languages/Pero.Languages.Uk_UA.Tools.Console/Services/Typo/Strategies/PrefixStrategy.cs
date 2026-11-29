using System.Buffers;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public sealed class PrefixStrategy : ITypoStrategy
{
    private static readonly SearchValues<char> _cafePtah = SearchValues.Create("кптфх");

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length > 1 && word[0] == 'с' && _cafePtah.Contains(word[1]))
        {
            typo = string.Concat("з", word.AsSpan(1));
            category = "Prefix З/С Rule Violation";
            return true;
        }

        if (word.Length > 1 && word[0] == 'з' && !_cafePtah.Contains(word[1]))
        {
            typo = string.Concat("с", word.AsSpan(1));
            category = "Prefix З/С Rule Violation";
            return true;
        }

        if (word.StartsWith("пре", StringComparison.Ordinal))
        {
            typo = string.Concat("при", word.AsSpan(3));
            category = "Prefix Пре/При Substitution";
            return true;
        }

        if (word.StartsWith("при", StringComparison.Ordinal))
        {
            typo = string.Concat("пре", word.AsSpan(3));
            category = "Prefix Пре/При Substitution";
            return true;
        }

        if (word.StartsWith("роз", StringComparison.Ordinal))
        {
            typo = string.Concat("рос", word.AsSpan(3));
            category = "Prefix Роз/Рос Surzhyk";
            return true;
        }

        if (word.StartsWith("без", StringComparison.Ordinal))
        {
            typo = string.Concat("бес", word.AsSpan(3));
            category = "Prefix Без/Бес Surzhyk";
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }
}
