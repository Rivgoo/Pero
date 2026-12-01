using System.Collections.Frozen;
using System.Text;

namespace Pero.Languages.Uk_UA.Tools.Console.Services.Typo.Strategies;

public readonly record struct ClassifiedTypoResult(
    string Typo,
    string ErrorClassId,
    string Domain,
    string Category,
    string? ExpectedRuleId = null);

public interface IClassifiedTypoStrategy : ITypoStrategy
{
    string PrimaryErrorClassId { get; }
    string Domain { get; }
    bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result);
}

/// <summary>TYP-A12 / TYP-A13: Expressive or stuck-key elongation (single-run and multi-run).</summary>
public sealed class ElongationStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-A12";
    public string Domain => "A";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 4)
        {
            result = default;
            return false;
        }

        int pos = random.Next(1, word.Length);
        int extra = random.Next(2, 5);
        string elongated = word.Insert(pos, new string(word[pos], extra));

        if (word.Length >= 6 && random.Next(3) == 0)
        {
            int pos2 = random.Next(0, pos);
            elongated = elongated.Insert(pos2, new string(elongated[pos2], 2));
            result = new ClassifiedTypoResult(elongated, "TYP-A13", "A", "Multi-Run Elongation", "UK_UA_SPELLING_ERROR");
            return true;
        }

        result = new ClassifiedTypoResult(elongated, "TYP-A12", "A", "Stuck-Key Elongation", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-B03..B06: Double adjacent transposition, skip-1 transposition, and interior typoglycemia.</summary>
public sealed class AnagramPermutationStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-B05";
    public string Domain => "B";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 6)
        {
            result = default;
            return false;
        }

        char[] chars = word.ToCharArray();
        int mode = random.Next(3);

        if (mode == 0 && word.Length >= 8)
        {
            int i1 = random.Next(1, (word.Length / 2) - 1);
            int i2 = random.Next(word.Length / 2, word.Length - 2);
            (chars[i1], chars[i1 + 1]) = (chars[i1 + 1], chars[i1]);
            (chars[i2], chars[i2 + 1]) = (chars[i2 + 1], chars[i2]);
            string candidate = new(chars);
            if (!string.Equals(candidate, word, StringComparison.Ordinal))
            {
                result = new ClassifiedTypoResult(candidate, "TYP-B03", "B", "Double Adjacent Transposition", "UK_UA_SPELLING_ERROR");
                return true;
            }
        }
        else if (mode == 1)
        {
            int idx = random.Next(1, word.Length - 3);
            (chars[idx], chars[idx + 2]) = (chars[idx + 2], chars[idx]);
            string candidate = new(chars);
            if (!string.Equals(candidate, word, StringComparison.Ordinal))
            {
                result = new ClassifiedTypoResult(candidate, "TYP-B04", "B", "Non-Adjacent Skip-1 Transposition", "UK_UA_SPELLING_ERROR");
                return true;
            }
        }

        int start = 1;
        int end = Math.Min(word.Length - 2, start + 4);
        for (int i = end; i > start; i--)
        {
            int j = random.Next(start, i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        string scrambled = new(chars);
        if (string.Equals(scrambled, word, StringComparison.Ordinal))
        {
            result = default;
            return false;
        }

        result = new ClassifiedTypoResult(scrambled, "TYP-B05", "B", "Multi-Character Permutation (Typoglycemia)", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-A16 / TYP-A17: Whole-word horizontal +1/-1 column shift on ЙЦУКЕН.</summary>
public sealed class HandShiftStrategy : IClassifiedTypoStrategy
{
    private static readonly FrozenDictionary<char, char> _shiftRight = new Dictionary<char, char>
    {
        ['й'] = 'ц', ['ц'] = 'у', ['у'] = 'к', ['к'] = 'е', ['е'] = 'н', ['н'] = 'г', ['г'] = 'ш', ['ш'] = 'щ', ['щ'] = 'з', ['з'] = 'х', ['х'] = 'ї',
        ['ф'] = 'і', ['і'] = 'в', ['в'] = 'а', ['а'] = 'п', ['п'] = 'р', ['р'] = 'о', ['о'] = 'л', ['л'] = 'д', ['д'] = 'ж', ['ж'] = 'є',
        ['я'] = 'ч', ['ч'] = 'с', ['с'] = 'м', ['м'] = 'и', ['и'] = 'т', ['т'] = 'ь', ['ь'] = 'б', ['б'] = 'ю'
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<char, char> _shiftLeft =
        _shiftRight.ToDictionary(static kv => kv.Value, static kv => kv.Key).ToFrozenDictionary();

    public string PrimaryErrorClassId => "TYP-A16";
    public string Domain => "A";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 4)
        {
            result = default;
            return false;
        }

        bool goRight = random.Next(2) == 0;
        FrozenDictionary<char, char> map = goRight ? _shiftRight : _shiftLeft;
        var sb = new StringBuilder(word.Length);

        for (int i = 0; i < word.Length; i++)
        {
            if (!map.TryGetValue(word[i], out char shifted))
            {
                result = default;
                return false;
            }

            sb.Append(shifted);
        }

        result = new ClassifiedTypoResult(
            sb.ToString(),
            goRight ? "TYP-A16" : "TYP-A17",
            "A",
            goRight ? "Whole-Word Hand Shift (+1 Right)" : "Whole-Word Hand Shift (-1 Left)",
            "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-A09 / TYP-H12: Single or double adjacent-key fat-finger insertion.</summary>
public sealed class FatFingerChordStrategy : IClassifiedTypoStrategy
{
    private static readonly FrozenDictionary<char, char> _primaryNeighbor = new Dictionary<char, char>
    {
        ['а'] = 'в', ['б'] = 'ь', ['в'] = 'а', ['г'] = 'н', ['д'] = 'л', ['е'] = 'к', ['ж'] = 'д', ['з'] = 'щ',
        ['и'] = 'м', ['і'] = 'в', ['й'] = 'ц', ['к'] = 'е', ['л'] = 'о', ['м'] = 'с', ['н'] = 'е', ['о'] = 'л',
        ['п'] = 'а', ['р'] = 'о', ['с'] = 'м', ['т'] = 'ь', ['у'] = 'к', ['ф'] = 'і', ['х'] = 'з', ['ц'] = 'у',
        ['ч'] = 'с', ['ш'] = 'щ', ['щ'] = 'ш', ['ь'] = 'б', ['ю'] = 'б', ['я'] = 'ч'
    }.ToFrozenDictionary();

    public string PrimaryErrorClassId => "TYP-A09";
    public string Domain => "A";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 4)
        {
            result = default;
            return false;
        }

        int pos1 = random.Next(1, word.Length - 1);
        if (!_primaryNeighbor.TryGetValue(word[pos1], out char neigh1))
        {
            result = default;
            return false;
        }

        if (word.Length >= 9 && random.Next(2) == 0)
        {
            int pos2 = random.Next((word.Length / 2) + 1, word.Length - 1);
            if (Math.Abs(pos2 - pos1) >= 2 && _primaryNeighbor.TryGetValue(word[pos2], out char neigh2))
            {
                int first = Math.Min(pos1, pos2);
                int second = Math.Max(pos1, pos2);
                char cFirst = first == pos1 ? neigh1 : neigh2;
                char cSecond = second == pos2 ? neigh2 : neigh1;

                string mutated = word.Insert(second, cSecond.ToString()).Insert(first, cFirst.ToString());
                result = new ClassifiedTypoResult(mutated, "TYP-H12", "H", "Double Adjacent Fat-Finger", "UK_UA_SPELLING_ERROR");
                return true;
            }
        }

        result = new ClassifiedTypoResult(word.Insert(pos1, neigh1.ToString()), "TYP-A09", "A", "Adjacent Fat-Finger Insertion", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-B11 / TYP-K16: Interior syllable dittography and mobile predictive-bar suffix stutter.</summary>
public sealed class DittographyHaplographyStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-B11";
    public string Domain => "B";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 6)
        {
            result = default;
            return false;
        }

        if (word.Length >= 8 && random.Next(2) == 0)
        {
            int sufLen = random.Next(3, Math.Min(6, word.Length / 2));
            string suffix = word[^sufLen..];
            result = new ClassifiedTypoResult(word + suffix, "TYP-K16", "K", "Mobile Predictive-Bar Suffix Stutter", "UK_UA_SPELLING_ERROR");
            return true;
        }

        int pos = random.Next(1, word.Length - 3);
        string syllable = word.Substring(pos, 2);
        result = new ClassifiedTypoResult(word.Insert(pos, syllable), "TYP-B11", "B", "Intra-Word Syllable Dittography", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-J01 / TYP-K06: Cross-OS ґ/' swap and mobile long-press diacritic miss (ї->і, є->е, ґ->г).</summary>
public sealed class CrossOsDiacriticStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-K06";
    public string Domain => "K";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        for (int i = 0; i < word.Length; i++)
        {
            switch (word[i])
            {
                case '\'':
                    result = new ClassifiedTypoResult(ReplaceAt(word, i, 'ґ'), "TYP-J01", "J", "Cross-OS Apostrophe/Ґ Swap", "UK_UA_SPELLING_ERROR");
                    return true;
                case 'ї':
                    result = new ClassifiedTypoResult(ReplaceAt(word, i, 'і'), "TYP-K06", "K", "Mobile Long-Press Diacritic Miss (ї->і)", "UK_UA_SPELLING_ERROR");
                    return true;
                case 'є':
                    result = new ClassifiedTypoResult(ReplaceAt(word, i, 'е'), "TYP-K06", "K", "Mobile Long-Press Diacritic Miss (є->е)", "UK_UA_SPELLING_ERROR");
                    return true;
                case 'ґ':
                    result = new ClassifiedTypoResult(ReplaceAt(word, i, 'г'), "TYP-K06", "K", "Mobile Long-Press Diacritic Miss (ґ->г)", "UK_UA_SPELLING_ERROR");
                    return true;
            }
        }

        result = default;
        return false;
    }

    private static string ReplaceAt(string word, int index, char replacement) =>
        string.Concat(word.AsSpan(0, index), replacement.ToString(), word.AsSpan(index + 1));
}

/// <summary>TYP-F04: Russian keyboard layout intrusion (и->ы, є->э, ї->ъ).</summary>
public sealed class RussianLayoutIntrusionStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-F04";
    public string Domain => "F";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        var indices = new List<(int Idx, char Replacement)>();
        for (int i = 0; i < word.Length; i++)
        {
            if (word[i] == 'и')
                indices.Add((i, 'ы'));
            else if (word[i] == 'є')
                indices.Add((i, 'э'));
            else if (word[i] == 'ї')
                indices.Add((i, 'ъ'));
        }

        if (indices.Count == 0)
        {
            result = default;
            return false;
        }

        (int idx, char rep) = indices[random.Next(indices.Count)];
        string mutated = string.Concat(word.AsSpan(0, idx), rep.ToString(), word.AsSpan(idx + 1));
        result = new ClassifiedTypoResult(mutated, "TYP-F04", "F", "Russian Layout Intrusion", "UK_UA_ARTIFACT_RUSSIAN_LAYOUT");
        return true;
    }
}

/// <summary>TYP-F01 / TYP-F03: Full EN->UK keyboard layout or partial mid-word layout switch.</summary>
public sealed class WrongLayoutEnToUkStrategy : IClassifiedTypoStrategy
{
    private static readonly FrozenDictionary<char, char> _ukToEn = new Dictionary<char, char>
    {
        ['й'] = 'q', ['ц'] = 'w', ['у'] = 'e', ['к'] = 'r', ['е'] = 't', ['н'] = 'y', ['г'] = 'u', ['ш'] = 'i', ['щ'] = 'o', ['з'] = 'p', ['х'] = '[', ['ї'] = ']',
        ['ф'] = 'a', ['і'] = 's', ['в'] = 'd', ['а'] = 'f', ['п'] = 'g', ['р'] = 'h', ['о'] = 'j', ['л'] = 'k', ['д'] = 'l', ['ж'] = ';', ['є'] = '\'',
        ['я'] = 'z', ['ч'] = 'x', ['с'] = 'c', ['м'] = 'v', ['и'] = 'b', ['т'] = 'n', ['ь'] = 'm', ['б'] = ',', ['ю'] = '.'
    }.ToFrozenDictionary();

    public string PrimaryErrorClassId => "TYP-F01";
    public string Domain => "F";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 4 || word.Contains('-', StringComparison.Ordinal) || word.Contains('\'', StringComparison.Ordinal))
        {
            result = default;
            return false;
        }

        // Avoid words ending on EN punctuation chars ('.', ',', ';', '[', ']', '\'') so sentence punctuation never collides
        char lastUk = word[^1];
        if (lastUk is 'б' or 'ю' or 'ж' or 'є' or 'х' or 'ї')
        {
            result = default;
            return false;
        }

        char firstUk = word[0];
        if (firstUk is 'б' or 'ю' or 'ж' or 'є' or 'х' or 'ї')
        {
            result = default;
            return false;
        }

        bool partialSwitch = word.Length >= 6 && random.Next(4) == 0;
        var sb = new StringBuilder(word.Length);
        int switchIdx = partialSwitch ? word.Length / 2 : word.Length;

        for (int i = 0; i < word.Length; i++)
        {
            if (i < switchIdx)
            {
                if (!_ukToEn.TryGetValue(word[i], out char enChar))
                {
                    result = default;
                    return false;
                }

                sb.Append(enChar);
            }
            else
            {
                sb.Append(word[i]);
            }
        }

        string mapped = sb.ToString();
        result = partialSwitch
            ? new ClassifiedTypoResult(mapped, "TYP-F03", "F", "Partial Mid-Word Layout Switch", "UK_UA_ARTIFACT_WRONG_LAYOUT")
            : new ClassifiedTypoResult(mapped, "TYP-F01", "F", "Wrong Keyboard Layout (EN->UK)", "UK_UA_ARTIFACT_WRONG_LAYOUT");
        return true;
    }
}

/// <summary>TYP-E06 / TYP-E10: JCUKEN punctuation-as-letter slip or lookalike backtick apostrophe.</summary>
public sealed class JcukenPunctuationSlipStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-E06";
    public string Domain => "E";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        int apoIdx = word.IndexOf('\'');
        if (apoIdx > 0 && apoIdx < word.Length - 1)
        {
            string backtick = string.Concat(word.AsSpan(0, apoIdx), "`", word.AsSpan(apoIdx + 1));
            result = new ClassifiedTypoResult(backtick, "TYP-E10", "E", "Lookalike Apostrophe Character", "UK_UA_ARTIFACT_STRAY_SYMBOL");
            return true;
        }

        if (word.Length < 5)
        {
            result = default;
            return false;
        }

        for (int i = 1; i < word.Length - 1; i++)
        {
            char? punct = word[i] switch
            {
                'б' => ',',
                'ж' => ';',
                'є' => '\'',
                'х' => '[',
                'ї' => ']',
                _ => null
            };

            if (punct.HasValue)
            {
                string mutated = string.Concat(word.AsSpan(0, i), punct.Value.ToString(), word.AsSpan(i + 1));
                result = new ClassifiedTypoResult(mutated, "TYP-E06", "E", "JCUKEN Punctuation-as-Letter", "UK_UA_ARTIFACT_STRAY_SYMBOL");
                return true;
            }
        }

        result = default;
        return false;
    }
}

/// <summary>TYP-A23 / TYP-K07: Mobile long-press top-row number popup intrusion.</summary>
public sealed class MobileDigitIntrusionStrategy : IClassifiedTypoStrategy
{
    private static readonly FrozenDictionary<char, char> _topRowToDigit = new Dictionary<char, char>
    {
        ['й'] = '1', ['ц'] = '2', ['у'] = '3', ['к'] = '4', ['е'] = '5',
        ['н'] = '6', ['г'] = '7', ['ш'] = '8', ['щ'] = '9', ['з'] = '0'
    }.ToFrozenDictionary();

    public string PrimaryErrorClassId => "TYP-K07";
    public string Domain => "K";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 4)
        {
            result = default;
            return false;
        }

        var hits = new List<(int Idx, char Digit)>();
        for (int i = 1; i < word.Length - 1; i++)
        {
            if (_topRowToDigit.TryGetValue(word[i], out char d))
                hits.Add((i, d));
        }

        if (hits.Count == 0)
        {
            result = default;
            return false;
        }

        (int idx, char digit) = hits[random.Next(hits.Count)];
        string mutated = string.Concat(word.AsSpan(0, idx), digit.ToString(), word.AsSpan(idx + 1));
        result = new ClassifiedTypoResult(mutated, "TYP-K07", "K", "Mobile Top-Row Digit Intrusion", "UK_UA_ARTIFACT_OCR_DIGIT");
        return true;
    }
}

/// <summary>TYP-M01: Pure-C# authentic UTF-8-as-CP1251 Mojibake generator.</summary>
public sealed class MojibakeStrategy : IClassifiedTypoStrategy
{
    private const string Cp1251HighChars =
        "\u0402\u0403\u201A\u0453\u201E\u2026\u2020\u2021\u20AC\u2030\u0409\u2039\u040A\u040C\u040B\u040F" +
        "\u0452\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u0098\u2122\u0459\u203A\u045A\u045C\u045B\u045F" +
        "\u00A0\u040E\u045E\u0408\u00A4\u0490\u00A6\u00A7\u0401\u00A9\u0404\u00AB\u00AC\u00AD\u00AE\u0407" +
        "\u00B0\u00B1\u0406\u0456\u0491\u00B5\u00B6\u00B7\u0451\u2116\u0454\u00BB\u0458\u0405\u0455\u0457" +
        "АБВГДЕЖЗИЙКЛМНОП" +
        "РСТУФХЦЧШЩЪЫЬЭЮЯ" +
        "абвгдежзийклмноп" +
        "рстуфхцчшщъыьэюя";

    public string PrimaryErrorClassId => "TYP-M01";
    public string Domain => "M";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        // Guard against 'И' (0xD0 0x98 -> undefined CP1251 control \u0098) and non-printable artifacts
        if (word.Length < 4 || word.Contains('\'') || word.Contains('-') || word.Contains('И'))
        {
            result = default;
            return false;
        }

        byte[] utf8 = Encoding.UTF8.GetBytes(word);
        var sb = new StringBuilder(utf8.Length);
        for (int i = 0; i < utf8.Length; i++)
        {
            byte b = utf8[i];
            if (b < 0x80)
            {
                sb.Append((char)b);
                continue;
            }

            char mapped = Cp1251HighChars[b - 0x80];
            if (mapped == '\u0098' || char.IsControl(mapped))
            {
                result = default;
                return false;
            }

            sb.Append(mapped);
        }

        result = new ClassifiedTypoResult(sb.ToString(), "TYP-M01", "M", "Windows-1251/UTF-8 Mojibake", "UK_UA_ARTIFACT_MOJIBAKE");
        return true;
    }
}

/// <summary>TYP-M14: Ukrainian Latynka phonetic transliteration generator.</summary>
public sealed class LatynkaTransliterationStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-M14";
    public string Domain => "M";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 5 || word.Contains('ь') || word.Contains('\'') || word.Contains('-'))
        {
            result = default;
            return false;
        }

        var sb = new StringBuilder(word.Length + 4);
        for (int i = 0; i < word.Length; i++)
        {
            string? mapped = word[i] switch
            {
                'а' => "a", 'б' => "b", 'в' => "v", 'г' => "h", 'ґ' => "g", 'д' => "d",
                'е' => "e", 'є' => "ie", 'ж' => "zh", 'з' => "z", 'и' => "y", 'і' => "i",
                'ї' => "yi", 'й' => "y", 'к' => "k", 'л' => "l", 'м' => "m", 'н' => "n",
                'о' => "o", 'п' => "p", 'р' => "r", 'с' => "s", 'т' => "t", 'у' => "u",
                'ф' => "f", 'х' => "kh", 'ц' => "ts", 'ч' => "ch", 'ш' => "sh", 'щ' => "shch",
                'ю' => "iu", 'я' => "ia",
                _ => null
            };

            if (mapped is null)
            {
                result = default;
                return false;
            }

            sb.Append(mapped);
        }

        result = new ClassifiedTypoResult(sb.ToString(), "TYP-M14", "M", "Transliterated Ukrainian (Latynka)", "UK_UA_ARTIFACT_TRANSLITERATION");
        return true;
    }
}

/// <summary>TYP-H16: Accidental CapsLock inverted case combined with a 1-edit typo.</summary>
public sealed class InvertedAndStickyCaseTypoStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-H16";
    public string Domain => "H";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 5 || word.Contains('-', StringComparison.Ordinal) || word.Contains('\'', StringComparison.Ordinal))
        {
            result = default;
            return false;
        }

        int removeIdx = random.Next(1, word.Length - 1);
        string omitted = word.Remove(removeIdx, 1);
        string inverted = char.ToLowerInvariant(omitted[0]) + omitted[1..].ToUpperInvariant();

        result = new ClassifiedTypoResult(inverted, "TYP-H16", "H", "Case Inversion + Omission Typo", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-H02 / TYP-H03: Chained elongation + substitution/omission compound typo.</summary>
public sealed class ChainedCompoundTypoStrategy : IClassifiedTypoStrategy
{
    public string PrimaryErrorClassId => "TYP-H03";
    public string Domain => "H";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 5 || word.Contains('-', StringComparison.Ordinal))
        {
            result = default;
            return false;
        }

        int omitIdx = random.Next(2, word.Length - 1);
        string omitted = word.Remove(omitIdx, 1);
        int stretchIdx = random.Next(0, omitIdx);
        string chained = omitted.Insert(stretchIdx, new string(omitted[stretchIdx], 3));

        result = new ClassifiedTypoResult(chained, "TYP-H03", "H", "Elongation + Omission", "UK_UA_SPELLING_ERROR");
        return true;
    }
}

/// <summary>TYP-K03 / TYP-K04: Mobile Shift/Backspace edge-key bleed at word start or end.</summary>
public sealed class MobileEdgeNoiseStrategy : IClassifiedTypoStrategy
{
    private static readonly char[] _leftEdge = ['я', 'ф'];
    private static readonly char[] _rightEdge = ['ю', 'є'];

    public string PrimaryErrorClassId => "TYP-K03";
    public string Domain => "K";

    public bool TryGenerate(string word, Random random, out string typo, out string category)
    {
        if (TryGenerateClassified(word, random, out ClassifiedTypoResult res))
        {
            typo = res.Typo;
            category = res.Category;
            return true;
        }

        typo = string.Empty;
        category = string.Empty;
        return false;
    }

    public bool TryGenerateClassified(string word, Random random, out ClassifiedTypoResult result)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(random);

        if (word.Length < 5 || word.Contains('-', StringComparison.Ordinal))
        {
            result = default;
            return false;
        }

        if (random.Next(2) == 0)
        {
            char noise = _rightEdge[random.Next(_rightEdge.Length)];
            result = new ClassifiedTypoResult(word + noise, "TYP-K03", "K", "Mobile Backspace-as-Edge-Key Slip", "UK_UA_SPELLING_ERROR");
            return true;
        }

        char leftNoise = _leftEdge[random.Next(_leftEdge.Length)];
        result = new ClassifiedTypoResult(leftNoise + word, "TYP-K04", "K", "Mobile Shift-as-Edge-Key Slip", "UK_UA_SPELLING_ERROR");
        return true;
    }
}
