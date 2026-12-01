using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class SurzhykSuffixHeuristic(float editCost = 0.35f, float confidence = 0.85f) : ISpellingHeuristic
{
    private static readonly (string Source, string Target)[] _inlineRules =
    [
        ("ірова", "юва"),
        ("ірова", "ува"),
        ("ірова", "ова"),
        ("щик", "ник"),
        ("чик", "яр"),
        ("ев", "ов"),
        ("ов", "ев"),
        ("ев", "ив")
    ];

    public string Name => "Ukrainian.SurzhykSuffix";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.Length < 4)
            return;

        string? materialized = null;
        HashSet<string>? emitted = null;

        for (int r = 0; r < _inlineRules.Length; r++)
        {
            (string source, string target) = _inlineRules[r];
            int hitIdx = word.IndexOf(source.AsSpan(), StringComparison.Ordinal);
            if (hitIdx < 0)
                continue;

            materialized ??= word.ToString();
            emitted ??= new HashSet<string>(StringComparer.Ordinal);

            int searchFrom = hitIdx;
            while (searchFrom >= 0 && searchFrom <= materialized.Length - source.Length)
            {
                string candidate = string.Concat(
                    materialized.AsSpan(0, searchFrom),
                    target,
                    materialized.AsSpan(searchFrom + source.Length));

                if (emitted.Add(candidate))
                    output.Add(new HeuristicCandidate(candidate, editCost, confidence, Name));

                searchFrom = materialized.IndexOf(source, searchFrom + 1, StringComparison.Ordinal);
            }
        }
    }
}
