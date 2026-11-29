using System.Text.RegularExpressions;
using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed partial class PrefixHeuristic(float editCost = 0.35f, float confidence = 0.85f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.Prefix";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        if (word.Length < 2)
            return;

        if (word[0] == 'с' && !CafePtahRegex().IsMatch(word))
            output.Add(new HeuristicCandidate(string.Concat("з", word[1..]), editCost, confidence, Name));

        if (word[0] == 'з' && CafePtahRegex().IsMatch(word))
            output.Add(new HeuristicCandidate(string.Concat("с", word[1..]), editCost, confidence, Name));

        if (word.StartsWith("рос", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("роз", word[3..]), editCost, confidence, Name));

        if (word.StartsWith("бес", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("без", word[3..]), editCost, confidence, Name));
    }

    [GeneratedRegex("^[сз][кптфх]", RegexOptions.NonBacktracking, matchTimeoutMilliseconds: 25)]
    private static partial Regex CafePtahRegex();
}
