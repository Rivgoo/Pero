using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class ApostropheHeuristic(float editCost = 0.25f, float confidence = 0.90f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.Apostrophe";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.Length < 2)
            return;

        for (int i = 0; i < word.Length - 1; i++)
        {
            // TYP-A20: Missing apostrophe after labial/prefix before iotated vowel
            if (IsLabialOrPrefix(word[i]) && IsIotated(word[i + 1]))
            {
                string inserted = string.Concat(word[..(i + 1)], "'", word[(i + 1)..]);
                output.Add(new HeuristicCandidate(inserted, editCost, confidence, Name));
            }

            // TYP-A21 / TYP-J01 / TYP-C11: Wrong char (1/й/є/ґ/ь) typed instead of apostrophe
            if (i + 2 < word.Length &&
                IsLabialOrPrefix(word[i]) &&
                IsApostropheConfusable(word[i + 1]) &&
                IsIotated(word[i + 2]))
            {
                string replaced = string.Concat(word[..(i + 1)], "'", word[(i + 2)..]);
                output.Add(new HeuristicCandidate(replaced, Math.Min(editCost, 0.18f), confidence, Name));
            }

            // TYP-C12: Hypercorrected false apostrophe removal ("св'ято" -> "свято")
            if (word[i] == '\'' && i > 0)
            {
                string removed = string.Concat(word[..i], word[(i + 1)..]);
                output.Add(new HeuristicCandidate(removed, Math.Min(editCost, 0.20f), confidence, Name));
            }
        }
    }

    private static bool IsLabialOrPrefix(char c) =>
        c is 'б' or 'п' or 'в' or 'м' or 'ф' or 'р' or 'д' or 'з' or 'с';

    private static bool IsIotated(char c) =>
        c is 'я' or 'ю' or 'є' or 'ї';

    private static bool IsApostropheConfusable(char c) =>
        c is '1' or 'й' or 'є' or 'ґ' or 'ь';
}
