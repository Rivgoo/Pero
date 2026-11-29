namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Controls whether corpus punctuation, digits, and non-word tokens break N-gram windows.
/// </summary>
public enum NgramBoundaryMode
{
    /// <summary>
    /// Flushes N-gram accumulation on any non-word separator (punctuation, digits, brackets, quotes, OOV words, newlines).
    /// Matches runtime <c>LogLinearCandidateRanker</c> contiguous word neighbors.
    /// </summary>
    StrictWordContiguous = 0,

    /// <summary>
    /// Allows internal commas within a clause while breaking on terminal punctuation, digits, brackets, and OOV words.
    /// </summary>
    SentenceBoundaryOnly = 1
}
