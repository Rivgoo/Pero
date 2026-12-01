using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class ConsonantSimplificationHeuristic(float editCost = 0.35f, float confidence = 0.85f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.ConsonantSimplification";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.IsEmpty)
            return;

        string text = word.ToString();

        if (text.Contains("стн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("стн", "сн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("сн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("сн", "стн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("стл", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("стл", "сл", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("сл", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("сл", "стл", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("ждн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("ждн", "жн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("жн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("жн", "ждн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("здн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("здн", "зн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("зн", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("зн", "здн", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("тч", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("тч", "чч", StringComparison.Ordinal), editCost, confidence, Name));

        if (text.Contains("шся", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(text.Replace("шся", "сся", StringComparison.Ordinal), editCost, confidence, Name));
    }
}
