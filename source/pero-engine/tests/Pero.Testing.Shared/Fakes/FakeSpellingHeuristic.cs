using Pero.Core.Pipeline;

namespace Pero.Testing.Shared.Fakes;

/// <summary>
/// Deterministic in-memory <see cref="ISpellingHeuristic"/> double recording call counts and observed words.
/// </summary>
public sealed class FakeSpellingHeuristic : ISpellingHeuristic
{
    private readonly Dictionary<string, List<HeuristicCandidate>> _mappings = new(StringComparer.Ordinal);
    private readonly List<string> _observedWords = [];

    public FakeSpellingHeuristic(string name = "Fake.Heuristic")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    public string Name { get; }
    public int CallCount => _observedWords.Count;
    public IReadOnlyList<string> ObservedWords => _observedWords;

    public FakeSpellingHeuristic Map(string inputWord, string candidateWord, float editCost = 0.25f, float confidence = 0.85f)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(inputWord);
        ArgumentException.ThrowIfNullOrWhiteSpace(candidateWord);

        if (!_mappings.TryGetValue(inputWord, out List<HeuristicCandidate>? list))
        {
            list = [];
            _mappings[inputWord] = list;
        }

        list.Add(new HeuristicCandidate(candidateWord, editCost, confidence, Name));
        return this;
    }

    public void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output)
    {
        ArgumentNullException.ThrowIfNull(output);

        string key = word.ToString();
        _observedWords.Add(key);

        if (_mappings.TryGetValue(key, out List<HeuristicCandidate>? candidates))
        {
            foreach (HeuristicCandidate candidate in candidates)
                output.Add(candidate);
        }
    }
}
