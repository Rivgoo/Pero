using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

public sealed class RuleOfNineHeuristic(float editCost = 0.45f, float confidence = 0.70f) : ISpellingHeuristic
{
    private static readonly (string Source, string Target)[] _iToYRules =
    [
        ("ді", "ди"),
        ("ті", "ти"),
        ("зі", "зи"),
        ("сі", "си"),
        ("ці", "ци"),
        ("чі", "чи"),
        ("ші", "ши"),
        ("жі", "жи"),
        ("рі", "ри")
    ];

    private static readonly (string Source, string Target)[] _yToIRules =
    [
        ("ди", "ді"),
        ("ти", "ті"),
        ("зи", "зі"),
        ("си", "сі"),
        ("ци", "ці"),
        ("чи", "чі"),
        ("ши", "ші"),
        ("жи", "жі"),
        ("ри", "рі")
    ];

    public string Name => "Ukrainian.RuleOfNine";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        if (word.Length < 2)
            return;

        string? text = null;

        if (word.Contains('і'))
        {
            text ??= word.ToString();
            EmitRuleCandidates(text, _iToYRules, output);
        }

        if (word.Contains('и'))
        {
            text ??= word.ToString();
            EmitRuleCandidates(text, _yToIRules, output);
        }
    }

    private void EmitRuleCandidates(
        string text,
        (string Source, string Target)[] rules,
        ICollection<HeuristicCandidate> output)
    {
        string allReplaced = text;
        var seen = new HashSet<string>(StringComparer.Ordinal) { text };

        foreach ((string source, string target) in rules)
        {
            allReplaced = allReplaced.Replace(source, target, StringComparison.Ordinal);

            int searchStart = 0;
            while (searchStart <= text.Length - source.Length)
            {
                int hitIndex = text.IndexOf(source, searchStart, StringComparison.Ordinal);
                if (hitIndex < 0)
                    break;

                string singleCandidate = string.Concat(
                    text.AsSpan(0, hitIndex),
                    target,
                    text.AsSpan(hitIndex + source.Length));

                if (seen.Add(singleCandidate))
                    output.Add(new HeuristicCandidate(singleCandidate, editCost, confidence, Name));

                searchStart = hitIndex + 1;
            }
        }

        if (seen.Add(allReplaced))
            output.Add(new HeuristicCandidate(allReplaced, editCost, confidence, Name));
    }
}
