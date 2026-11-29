using System.Collections.Frozen;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Identity;
using Pero.Core.Pipeline;
using Pero.Core.Text;

namespace Pero.Engine.Analysis;

/// <summary>
/// Shared base implementation for sentence, paragraph, and document analyzers providing cached rule lookups
/// and concise diagnostic reporting helpers without constructor virtual-dispatch hazards.
/// </summary>
public abstract class BaseAnalyzerComponent : IAnalysisComponent
{
    private readonly Lazy<FrozenDictionary<RuleId, RuleDescriptor>> _ruleLookup;

    protected BaseAnalyzerComponent() =>
        _ruleLookup = new Lazy<FrozenDictionary<RuleId, RuleDescriptor>>(
            () => SupportedRules.ToFrozenDictionary(static r => r.Id),
            LazyThreadSafetyMode.PublicationOnly);

    public abstract string Name { get; }
    public virtual AnalyzerPhase Phase => AnalyzerPhase.PostSpelling;
    public abstract IReadOnlyCollection<RuleDescriptor> SupportedRules { get; }

    protected RuleDescriptor GetRule(RuleId ruleId) =>
        _ruleLookup.Value.TryGetValue(ruleId, out RuleDescriptor? descriptor)
            ? descriptor
            : throw new KeyNotFoundException($"Rule '{ruleId}' is not declared in analyzer '{Name}'.");

    protected void ReportReplacement(
        IDiagnosticCollector collector,
        Token token,
        RuleId ruleId,
        string replacementText,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(replacementText);

        if (!collector.IsRuleEnabled(ruleId))
            return;

        RuleDescriptor rule = GetRule(ruleId);
        SuggestedFix fix = SuggestedFix.Replace(token.Span, replacementText, confidence);
        collector.Report(DiagnosticFactory.FromToken(rule, token, [fix], messageArgs, confidence, Name));
    }

    protected void ReportReplacement(
        IDiagnosticCollector collector,
        IReadOnlyList<Token> tokens,
        RuleId ruleId,
        string replacementText,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(replacementText);

        if (tokens.Count == 0 || !collector.IsRuleEnabled(ruleId))
            return;

        RuleDescriptor rule = GetRule(ruleId);
        var span = TextSpan.FromBounds(tokens[0].Span.Start, tokens[^1].Span.End);
        SuggestedFix fix = SuggestedFix.Replace(span, replacementText, confidence);
        collector.Report(DiagnosticFactory.FromTokens(rule, tokens, [fix], messageArgs, confidence, Name));
    }

    protected void ReportFixes(
        IDiagnosticCollector collector,
        Token token,
        RuleId ruleId,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(fixes);

        if (!collector.IsRuleEnabled(ruleId))
            return;

        RuleDescriptor rule = GetRule(ruleId);
        collector.Report(DiagnosticFactory.FromToken(rule, token, fixes, messageArgs, confidence, Name));
    }

    protected void ReportFixes(
        IDiagnosticCollector collector,
        IReadOnlyList<Token> tokens,
        RuleId ruleId,
        IReadOnlyList<SuggestedFix> fixes,
        IReadOnlyDictionary<string, string>? messageArgs = null,
        float confidence = 1.0f)
    {
        ArgumentNullException.ThrowIfNull(collector);
        ArgumentNullException.ThrowIfNull(tokens);
        ArgumentNullException.ThrowIfNull(fixes);

        if (tokens.Count == 0 || !collector.IsRuleEnabled(ruleId))
            return;

        RuleDescriptor rule = GetRule(ruleId);
        collector.Report(DiagnosticFactory.FromTokens(rule, tokens, fixes, messageArgs, confidence, Name));
    }
}
