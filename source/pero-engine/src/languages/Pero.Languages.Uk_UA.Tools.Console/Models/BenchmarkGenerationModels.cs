namespace Pero.Languages.Uk_UA.Tools.Console.Models;

public sealed class GeneratedTypoBenchmarkSuite
{
    public string SchemaVersion { get; set; } = "1.0.0";
    public string Language { get; set; } = "uk-UA";
    public string Description { get; set; } = "Stratified 13-domain Ukrainian typographical benchmark suite.";
    public List<GeneratedTypoBenchmarkCase> Cases { get; set; } = [];
}

public sealed class GeneratedTypoBenchmarkCase
{
    public string Id { get; set; } = string.Empty;
    public string ErrorClassId { get; set; } = string.Empty;
    public string Domain { get; set; } = string.Empty;
    public string SeverityTier { get; set; } = "Core";
    public string Input { get; set; } = string.Empty;
    public string TargetSpanText { get; set; } = string.Empty;
    public string? ExpectedTop1 { get; set; }
    public List<string> AcceptableTop1Alternatives { get; set; } = [];
    public string? ExpectedRuleId { get; set; }
    public string? ExpectedFixKind { get; set; }
    public string? MustApplyCleanlyTo { get; set; }
    public bool ExpectAbstention { get; set; }
    public bool VerifyConvergence { get; set; } = true;
    public List<string> Tags { get; set; } = [];
}

public sealed class GeneratedNegativeImmunitySuite
{
    public string SchemaVersion { get; set; } = "1.0.0";
    public string Language { get; set; } = "uk-UA";
    public string Description { get; set; } = "Clean Ukrainian prose & edge-case false-positive immunity suite.";
    public List<GeneratedNegativeImmunityCase> Cases { get; set; } = [];
}

public sealed class GeneratedNegativeImmunityCase
{
    public string Id { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Input { get; set; } = string.Empty;
    public bool AllowStyleInfoOnly { get; set; }
    public List<string> Tags { get; set; } = [];
}
