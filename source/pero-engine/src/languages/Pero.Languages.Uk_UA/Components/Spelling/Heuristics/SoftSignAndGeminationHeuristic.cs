using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

/// <summary>
/// Recovers Ukrainian soft-sign hypercorrections/substitutions (TYP-C10, TYP-C11)
/// and lost consonant gemination (TYP-C08: "житя" -> "життя", "знаня" -> "знання").
/// </summary>
public sealed class SoftSignAndGeminationHeuristic(float editCost = 0.25f, float confidence = 0.88f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.SoftSignAndGemination";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.Length < 3)
            return;

        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];

            if (c == 'ь' && i > 0)
            {
                // Remove false soft sign ("нічь" -> "ніч", "україньський" -> "український")
                output.Add(new HeuristicCandidate(string.Concat(word[..i], word[(i + 1)..]), editCost, confidence, Name));

                // Replace soft sign with apostrophe ("любовью" -> "любов'ю")
                if (i + 1 < word.Length && word[i + 1] is 'я' or 'ю' or 'є' or 'ї')
                    output.Add(new HeuristicCandidate(string.Concat(word[..i], "'", word[(i + 1)..]), editCost, confidence, Name));
            }
            else if (i > 0 && i + 1 < word.Length &&
                     IsGeminableConsonant(c) &&
                     word[i - 1] != c &&
                     word[i + 1] != c &&
                     IsVowel(word[i + 1]))
            {
                // Restore lost gemination ("житя" -> "життя", "знаня" -> "знання", "обличя" -> "обличчя")
                output.Add(new HeuristicCandidate(
                    string.Concat(word[..(i + 1)], word.Slice(i, 1), word[(i + 1)..]),
                    editCost,
                    confidence,
                    Name));
            }
        }
    }

    private static bool IsGeminableConsonant(char c) =>
        c is 'н' or 'л' or 'т' or 'д' or 'з' or 'с' or 'ц' or 'ч' or 'ш' or 'ж';

    private static bool IsVowel(char c) =>
        c is 'а' or 'е' or 'є' or 'и' or 'і' or 'ї' or 'о' or 'у' or 'ю' or 'я';
}
