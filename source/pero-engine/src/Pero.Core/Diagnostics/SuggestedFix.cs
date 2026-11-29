using Pero.Core.Common.Guards;
using Pero.Core.Text;

namespace Pero.Core.Diagnostics;

/// <summary>
/// Structured remediation option composed of one or more atomic <see cref="TextEdit"/>s.
/// </summary>
public sealed record SuggestedFix
{
    public SuggestedFix(
        FixKind kind,
        IReadOnlyList<TextEdit> edits,
        float confidence = 1.0f,
        string? displayLabelKey = null)
    {
        Guard.DefinedEnum(kind);
        Guard.NotNullOrEmpty(edits);
        Guard.NonNegative(confidence);

        Kind = kind;
        Edits = edits;
        Confidence = confidence;
        DisplayLabelKey = displayLabelKey;
    }

    public FixKind Kind { get; }
    public IReadOnlyList<TextEdit> Edits { get; }
    public float Confidence { get; }
    public string? DisplayLabelKey { get; }

    public static SuggestedFix Replace(
        TextSpan span,
        string replacementText,
        float confidence = 1.0f,
        string? displayLabelKey = null) =>
        new(FixKind.Replace, [new TextEdit(span, replacementText)], confidence, displayLabelKey);

    public static SuggestedFix Split(
        TextSpan span,
        string replacementText,
        float confidence = 1.0f,
        string? displayLabelKey = null) =>
        new(FixKind.Split, [new TextEdit(span, replacementText)], confidence, displayLabelKey);

    public static SuggestedFix Merge(
        TextSpan span,
        string replacementText,
        float confidence = 1.0f,
        string? displayLabelKey = null) =>
        new(FixKind.Merge, [new TextEdit(span, replacementText)], confidence, displayLabelKey);

    public static SuggestedFix Insert(
        int position,
        string insertedText,
        float confidence = 1.0f,
        string? displayLabelKey = null) =>
        new(FixKind.Insert, [new TextEdit(new TextSpan(position, 0), insertedText)], confidence, displayLabelKey);

    public static SuggestedFix Delete(
        TextSpan span,
        string? displayLabelKey = "fix.delete_symbol",
        float confidence = 1.0f) =>
        new(FixKind.Delete, [new TextEdit(span, string.Empty)], confidence, displayLabelKey);
}
