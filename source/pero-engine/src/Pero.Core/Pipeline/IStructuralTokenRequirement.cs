namespace Pero.Core.Pipeline;

/// <summary>
/// Controls which token stream projection an <see cref="IParagraphAnalyzer"/> receives
/// during incremental Tier-2 mega-paragraph processing.
/// </summary>
public enum ParagraphProjectionMode : byte
{
    StructuralPunctuationOnly = 0,
    FullParagraphTokens = 1
}

/// <summary>
/// Optional capability contract for <see cref="IParagraphAnalyzer"/> implementations that require
/// full paragraph tokens (e.g., reporting verbs or rubrication markers) when dialogue, quote,
/// or list cues are present inside a mega-paragraph.
/// </summary>
public interface IStructuralTokenRequirement
{
    ParagraphProjectionMode ProjectionMode { get; }
}
