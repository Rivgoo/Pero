using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class VerbEndingHeuristic(float editCost = 0.35f, float confidence = 0.85f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.VerbEnding";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        if (word.Length < 2)
            return;

        if (word.EndsWith("ця", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat(word[..^2], "ться"), editCost, confidence, Name));

        if (word.EndsWith("тця", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat(word[..^3], "ться"), editCost, confidence, Name));

        if (word.EndsWith("ся", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat(word[..^2], "шся"), editCost, confidence, Name));

        if (word.EndsWith("т", StringComparison.Ordinal) || word.EndsWith("ть", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat(word, "ь"), editCost, confidence, Name));
    }
}
