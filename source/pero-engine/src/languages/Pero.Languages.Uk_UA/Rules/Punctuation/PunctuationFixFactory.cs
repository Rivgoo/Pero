using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Languages.Uk_UA.Rules.Punctuation;

/// <summary>
/// Constructs visually hoverable non-empty <see cref="TextSpan"/> anchors and atomic single/paired
/// <see cref="SuggestedFix"/> edits for punctuation insertion, deletion, and replacement.
/// </summary>
internal static class PunctuationFixFactory
{
    public static (TextSpan VisualSpan, SuggestedFix Fix) InsertMarkAfter(
        Token precedingToken,
        string mark,
        float confidence = 0.90f,
        string displayLabelKey = "fix.insert")
    {
        TextSpan span = precedingToken.Span;
        SuggestedFix fix = SuggestedFix.Replace(span, $"{precedingToken.Text}{mark}", confidence, displayLabelKey);
        return (span, fix);
    }

    public static (TextSpan VisualSpan, SuggestedFix Fix) InsertCommaAfter(
        Token precedingToken,
        float confidence = 0.90f) =>
        InsertMarkAfter(precedingToken, ",", confidence, "fix.insert");

    public static (TextSpan VisualSpan, SuggestedFix Fix) WrapIslandWithCommas(
        Token? tokenBeforeIsland,
        Token islandStart,
        Token islandEnd,
        bool needsLeftComma,
        bool needsRightComma,
        float confidence = 0.90f)
    {
        var edits = new List<TextEdit>(2);

        if (needsLeftComma && tokenBeforeIsland is not null)
            edits.Add(new TextEdit(tokenBeforeIsland.Span, $"{tokenBeforeIsland.Text},"));

        if (needsRightComma)
            edits.Add(new TextEdit(islandEnd.Span, $"{islandEnd.Text},"));

        TextSpan visualSpan = TextSpan.FromBounds(islandStart.Span.Start, islandEnd.Span.End);
        var fix = new SuggestedFix(FixKind.Replace, edits, confidence, "fix.insert");
        return (visualSpan, fix);
    }

    public static (TextSpan VisualSpan, SuggestedFix Fix) DeletePunctuationToken(
        Token punctToken,
        float confidence = 0.92f)
    {
        SuggestedFix fix = SuggestedFix.Delete(punctToken.Span, "fix.delete_symbol", confidence);
        return (punctToken.Span, fix);
    }

    public static (TextSpan VisualSpan, SuggestedFix Fix) ReplaceSpan(
        TextSpan span,
        string replacement,
        float confidence = 0.90f,
        string displayLabelKey = "fix.replace")
    {
        SuggestedFix fix = SuggestedFix.Replace(span, replacement, confidence, displayLabelKey);
        return (span, fix);
    }

    public static (TextSpan VisualSpan, SuggestedFix Fix) ReplaceTokens(
        IReadOnlyList<Token> tokens,
        string replacement,
        float confidence = 0.90f,
        string displayLabelKey = "fix.replace")
    {
        TextSpan span = TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);
        return (span, SuggestedFix.Replace(span, replacement, confidence, displayLabelKey));
    }
}
