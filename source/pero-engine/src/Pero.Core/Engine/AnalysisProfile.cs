using Pero.Core.Common.Guards;
using Pero.Core.Diagnostics;
using Pero.Core.Identity;

namespace Pero.Core.Engine;

/// <summary>
/// Per-request configuration governing active rules, severity overrides, session ignores, and language options.
/// </summary>
public sealed record AnalysisProfile
{
    public AnalysisProfile(
        IReadOnlySet<RuleId>? disabledRules = null,
        IReadOnlySet<RuleId>? enabledRules = null,
        IReadOnlySet<DiagnosticCategory>? disabledCategories = null,
        IReadOnlyDictionary<RuleId, DiagnosticSeverity>? severityOverrides = null,
        IReadOnlySet<string>? sessionIgnoredWords = null,
        IReadOnlyDictionary<string, string>? languageOptions = null,
        int maxSuggestionsPerDiagnostic = 5)
    {
        Guard.Positive(maxSuggestionsPerDiagnostic);

        DisabledRules = disabledRules;
        EnabledRules = enabledRules;
        DisabledCategories = disabledCategories;
        SeverityOverrides = severityOverrides;
        SessionIgnoredWords = sessionIgnoredWords;
        LanguageOptions = languageOptions;
        MaxSuggestionsPerDiagnostic = maxSuggestionsPerDiagnostic;
    }

    public static AnalysisProfile Default { get; } = new();

    public IReadOnlySet<RuleId>? DisabledRules { get; }
    public IReadOnlySet<RuleId>? EnabledRules { get; }
    public IReadOnlySet<DiagnosticCategory>? DisabledCategories { get; }
    public IReadOnlyDictionary<RuleId, DiagnosticSeverity>? SeverityOverrides { get; }
    public IReadOnlySet<string>? SessionIgnoredWords { get; }
    public IReadOnlyDictionary<string, string>? LanguageOptions { get; }
    public int MaxSuggestionsPerDiagnostic { get; }

    public bool IsRuleEnabled(RuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return IsRuleEnabled(descriptor.Id, descriptor.Category, descriptor.EnabledByDefault);
    }

    public bool IsRuleEnabled(RuleId ruleId, DiagnosticCategory category, bool enabledByDefault = true)
    {
        if (DisabledRules is not null && DisabledRules.Contains(ruleId))
            return false;

        if (EnabledRules is not null && EnabledRules.Contains(ruleId))
            return true;

        if (DisabledCategories is not null && DisabledCategories.Contains(category))
            return false;

        return enabledByDefault;
    }

    public DiagnosticSeverity ResolveSeverity(RuleDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);

        if (SeverityOverrides is not null && SeverityOverrides.TryGetValue(descriptor.Id, out var overridden))
            return overridden;

        return descriptor.DefaultSeverity;
    }

    public string? GetLanguageOption(string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return LanguageOptions is not null && LanguageOptions.TryGetValue(key, out string? value) ? value : null;
    }
}
