namespace Pero.Tools.Compiler.Models;

/// <summary>
/// Selects how logarithmic N-gram frequencies are mapped onto the 8-bit [1..255] score range.
/// </summary>
public enum NgramQuantizationMode
{
    /// <summary>
    /// Normalizes against <c>max(ln(maxObservedCount + 1), MinAdaptiveMaxLog)</c> for full [1..255] dynamic range on any corpus size.
    /// </summary>
    AdaptiveCorpusMax = 0,

    /// <summary>
    /// Normalizes against a fixed <c>AssumedMaxLog</c> denominator for cross-corpus calibration.
    /// </summary>
    FixedAssumedMaxLog = 1
}
