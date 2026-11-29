namespace Pero.Core.Identity;

/// <summary>
/// Strongly-typed identifier for a linguistic rule or diagnostic check.
/// </summary>
public readonly record struct RuleId
{
    public RuleId(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        Value = value;
    }

    public string Value { get; }

    public override string ToString() => Value;
}
