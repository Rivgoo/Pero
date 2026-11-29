using Pero.Core.Common.Guards;

namespace Pero.Core.Pipeline;

public readonly record struct HeuristicCandidate
{
    public HeuristicCandidate(string word, float editCost, float confidence, string heuristicName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(word);
        Guard.NonNegative(editCost);
        Guard.InRange(confidence, 0f, 1f);
        ArgumentException.ThrowIfNullOrWhiteSpace(heuristicName);

        Word = word;
        EditCost = editCost;
        Confidence = confidence;
        HeuristicName = heuristicName;
    }

    public string Word { get; }
    public float EditCost { get; }
    public float Confidence { get; }
    public string HeuristicName { get; }
}
