namespace Pero.Tests.Languages.Uk_UA.Benchmarks;

public sealed class TypoBenchmarkSuite
{
    public string SchemaVersion { get; set; } = "1.0.0";
    public string Language { get; set; } = "uk-UA";
    public string Description { get; set; } = string.Empty;
    public List<TypoBenchmarkCase> Cases { get; init; } = [];
}

public sealed class TypoBenchmarkCase
{
    public string Id { get; set; } = string.Empty;
    public string ErrorClassId { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string SeverityTier { get; set; } = "Core";
    public string Input { get; set; } = string.Empty;
    public string TargetSpanText { get; set; } = string.Empty;
    public string? ExpectedTop1 { get; set; }
    public List<string> AcceptableTop1Alternatives { get; init; } = [];
    public string? ExpectedRuleId { get; set; }
    public string? ExpectedFixKind { get; set; }
    public string? MustApplyCleanlyTo { get; set; }
    public bool ExpectAbstention { get; set; }
    public bool VerifyConvergence { get; set; } = true;
    public List<string> Tags { get; init; } = [];
}

public sealed class NegativeImmunitySuite
{
    public string SchemaVersion { get; set; } = "1.0.0";
    public string Language { get; set; } = "uk-UA";
    public string Description { get; set; } = string.Empty;
    public List<NegativeImmunityCase> Cases { get; init; } = [];
}

public sealed class NegativeImmunityCase
{
    public string Id { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public bool AllowStyleInfoOnly { get; set; }
    public List<string> Tags { get; init; } = [];
}
