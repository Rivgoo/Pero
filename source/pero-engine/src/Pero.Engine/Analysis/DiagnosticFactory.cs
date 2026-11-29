using System.Text;
using Pero.Core.Common.Guards;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Text;

namespace Pero.Engine.Analysis;

/// <summary>
/// Stateless helper constructing normalized <see cref="Diagnostic"/> instances from tokens or spans.
/// </summary>
public static class DiagnosticFactory
{
    public static Diagnostic FromToken(
        RuleDescriptor rule,
        Token token,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f,
        string? sourceAnalyzer = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(fixes);

        return new Diagnostic(
            rule.Id,
            rule.Category,
            rule.DefaultSeverity,
            token.Span,
            token.Text,
            fixes,
            messageArgs,
            confidence,
            sourceAnalyzer);
    }

    public static Diagnostic FromTokens(
        RuleDescriptor rule,
        IReadOnlyList<Token> tokens,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f,
        string? sourceAnalyzer = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        Guard.NotNullOrEmpty(tokens);
        ArgumentNullException.ThrowIfNull(fixes);

        var span = TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);
        string original = ExtractOriginalText(tokens);

        return new Diagnostic(
            rule.Id,
            rule.Category,
            rule.DefaultSeverity,
            span,
            original,
            fixes,
            messageArgs,
            confidence,
            sourceAnalyzer);
    }

    public static Diagnostic FromSpan(
        RuleDescriptor rule,
        TextSpan normalizedSpan,
        string normalizedDocumentText,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f,
        string? sourceAnalyzer = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(normalizedDocumentText);
        ArgumentNullException.ThrowIfNull(fixes);

        string original = normalizedSpan.End <= normalizedDocumentText.Length
            ? normalizedDocumentText.Substring(normalizedSpan.Start, normalizedSpan.Length)
            : string.Empty;

        return new Diagnostic(
            rule.Id,
            rule.Category,
            rule.DefaultSeverity,
            normalizedSpan,
            original,
            fixes,
            messageArgs,
            confidence,
            sourceAnalyzer);
    }

    public static string ExtractOriginalText(IReadOnlyList<Token> tokens)
    {
        Guard.NotNullOrEmpty(tokens);

        if (tokens.Count == 1)
            return tokens[0].Text;

        var builder = new StringBuilder();
        for (int i = 0; i < tokens.Count; i++)
            builder.Append(tokens[i].Text);

        return builder.ToString();
    }
}
