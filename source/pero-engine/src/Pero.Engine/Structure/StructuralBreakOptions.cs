namespace Pero.Engine.Structure;

public sealed class StructuralBreakOptions
{
    public StructuralBreakOptions(
        IReadOnlySet<string> terminators,
        IReadOnlySet<string> closingPunctuation,
        bool breakParagraphOnBlankLine = true,
        bool breakParagraphAfterColonOrTerminatorNewLine = true,
        bool breakParagraphBeforeListMarker = true)
    {
        ArgumentNullException.ThrowIfNull(terminators);
        ArgumentNullException.ThrowIfNull(closingPunctuation);

        Terminators = terminators;
        ClosingPunctuation = closingPunctuation;
        BreakParagraphOnBlankLine = breakParagraphOnBlankLine;
        BreakParagraphAfterColonOrTerminatorNewLine = breakParagraphAfterColonOrTerminatorNewLine;
        BreakParagraphBeforeListMarker = breakParagraphBeforeListMarker;
    }

    public IReadOnlySet<string> Terminators { get; }
    public IReadOnlySet<string> ClosingPunctuation { get; }
    public bool BreakParagraphOnBlankLine { get; }
    public bool BreakParagraphAfterColonOrTerminatorNewLine { get; }
    public bool BreakParagraphBeforeListMarker { get; }
}
