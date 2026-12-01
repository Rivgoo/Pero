using Pero.Core.Pipeline;

namespace Pero.Languages.Uk_UA.Components.Spelling.Heuristics;

/// <summary>
/// Ultra-low-cost recovery for cross-OS, JCUKEN apostrophe-for-є, and mobile long-press Ukrainian diacritic
/// collisions (TYP-J01, TYP-K06, TYP-C18, TYP-E06): ґ <-> ', ' -> є, і <-> ї, е <-> є, г <-> ґ.
/// </summary>
public sealed class CrossOsDiacriticHeuristic(float editCost = 0.14f, float confidence = 0.90f) : ISpellingHeuristic
{
    public string Name => "Ukrainian.CrossOsDiacritic";

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        if (word.Length < 2)
            return;

        for (int i = 0; i < word.Length; i++)
        {
            char c = word[i];
            switch (c)
            {
                case 'ґ':
                    EmitReplaced(word, i, '\'', output);
                    EmitReplaced(word, i, 'г', output);
                    break;
                case '\'':
                    EmitReplaced(word, i, 'ґ', output);
                    EmitReplaced(word, i, 'є', output);
                    break;
                case 'і':
                    EmitReplaced(word, i, 'ї', output);
                    break;
                case 'ї':
                    EmitReplaced(word, i, 'і', output);
                    break;
                case 'е':
                    EmitReplaced(word, i, 'є', output);
                    break;
                case 'є':
                    EmitReplaced(word, i, 'е', output);
                    break;
                case 'г':
                    EmitReplaced(word, i, 'ґ', output);
                    break;
            }
        }
    }

    private void EmitReplaced(ReadOnlySpan<char> word, int index, char replacement, ICollection<HeuristicCandidate> output)
    {
        string candidate = string.Concat(word[..index], replacement.ToString(), word[(index + 1)..]);
        output.Add(new HeuristicCandidate(candidate, editCost, confidence, Name));
    }
}
