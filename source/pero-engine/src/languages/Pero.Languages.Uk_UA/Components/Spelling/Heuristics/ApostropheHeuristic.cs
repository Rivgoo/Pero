using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class ApostropheHeuristic(float editCost = 0.25f, float confidence = 0.90f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.Apostrophe";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        for (int i = 0; i < word.Length - 1; i++)
        {
            if (IsLabialOrPrefix(word[i]) && IsIotated(word[i + 1]))
            {
                string candidate = string.Concat(word[..(i + 1)], "'", word[(i + 1)..]);
                output.Add(new HeuristicCandidate(candidate, editCost, confidence, Name));
            }
        }
    }

    private static bool IsLabialOrPrefix(char c) =>
        c is 'б' or 'п' or 'в' or 'м' or 'ф' or 'р' or 'д' or 'з' or 'с';

    private static bool IsIotated(char c) =>
        c is 'я' or 'ю' or 'є' or 'ї';
}
