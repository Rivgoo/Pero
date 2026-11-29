namespace Pero.Core.Pipeline;

public interface ISpellingHeuristic
{
    string Name { get; }

    void Generate(ReadOnlySpan<char> word, ICollection<HeuristicCandidate> output);
}
