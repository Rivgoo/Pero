using Pero.Core.Common.Guards;
using Pero.Core.Identity;

namespace Pero.Core.Diagnostics;

/// <summary>
/// Declarative metadata describing a linguistic rule's classification, scope, and arbitration priority.
/// </summary>
public sealed record RuleDescriptor
{
    public RuleDescriptor(
        RuleId id,
        DiagnosticCategory category,
        DiagnosticSeverity defaultSeverity,
        AnalysisScope scope,
        int arbitrationPriority,
        bool enabledByDefault = true,
        IReadOnlySet<string>? tags = null)
    {
        Guard.DefinedEnum(category);
        Guard.DefinedEnum(defaultSeverity);
        Guard.DefinedEnum(scope);
        Guard.InRange(arbitrationPriority, 0, 100);

        Id = id;
        Category = category;
        DefaultSeverity = defaultSeverity;
        Scope = scope;
        ArbitrationPriority = arbitrationPriority;
        EnabledByDefault = enabledByDefault;
        Tags = tags;
    }

    public RuleId Id { get; }
    public DiagnosticCategory Category { get; }
    public DiagnosticSeverity DefaultSeverity { get; }
    public AnalysisScope Scope { get; }
    public int ArbitrationPriority { get; }
    public bool EnabledByDefault { get; }
    public IReadOnlySet<string>? Tags { get; }
}
