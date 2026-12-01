using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class PrefixHeuristic(float editCost = 0.35f, float confidence = 0.85f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.Prefix";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.Length < 2)
            return;

        if (word[0] == 'с' && !IsCafePtahConsonant(word[1]))
            output.Add(new HeuristicCandidate(string.Concat("з", word[1..]), editCost, confidence, Name));

        if (word[0] == 'з' && IsCafePtahConsonant(word[1]))
            output.Add(new HeuristicCandidate(string.Concat("с", word[1..]), editCost, confidence, Name));

        if (word.StartsWith("рос", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("роз", word[3..]), editCost, confidence, Name));

        if (word.StartsWith("бес", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("без", word[3..]), editCost, confidence, Name));

        if (word.Length >= 5 && word.StartsWith("пре", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("при", word[3..]), editCost, confidence, Name));

        if (word.Length >= 5 && word.StartsWith("при", StringComparison.Ordinal))
            output.Add(new HeuristicCandidate(string.Concat("пре", word[3..]), editCost, confidence, Name));
    }

    private static bool IsCafePtahConsonant(char c) =>
        c is 'к' or 'п' or 'т' or 'ф' or 'х';
}
