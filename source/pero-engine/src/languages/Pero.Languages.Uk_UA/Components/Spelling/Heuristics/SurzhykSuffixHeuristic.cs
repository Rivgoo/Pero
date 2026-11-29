using System.Text.RegularExpressions;
using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed partial class SurzhykSuffixHeuristic(float editCost = 0.45f, float confidence = 0.80f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.SurzhykSuffix";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        if (word.Length < 4)
            return;

        string? text = null;

        if (IrovatyRegex().IsMatch(word))
        {
            text ??= word.ToString();
            output.Add(new HeuristicCandidate(IrovatyRegex().Replace(text, "юват$1"), editCost, confidence, Name));
        }

        if (ShtykRegex().IsMatch(word))
        {
            text ??= word.ToString();
            output.Add(new HeuristicCandidate(ShtykRegex().Replace(text, "ник$1"), editCost, confidence, Name));
        }
    }

    [GeneratedRegex("іроват(и|ь)$", RegexOptions.NonBacktracking, matchTimeoutMilliseconds: 25)]
    private static partial Regex IrovatyRegex();

    [GeneratedRegex("щик(а|у|ом|ів)?$", RegexOptions.NonBacktracking, matchTimeoutMilliseconds: 25)]
    private static partial Regex ShtykRegex();
}
