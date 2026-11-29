namespace Pero.Core.Common.Errors;

/// <summary>
/// Represents a property-level validation error targeting a specific input field or configuration parameter.
/// </summary>
public sealed class FieldError : Error
{
    public FieldError(
        string propertyName,
        string rule,
        string description,
        IReadOnlyDictionary<string, object>? parameters = null)
        : base(BuildCode(propertyName, rule), description, ErrorType.Validation, parameters)
    {
        PropertyName = propertyName;
        Rule = rule;
    }

    public string PropertyName { get; }
    public string Rule { get; }

    public override bool Equals(Error? other) =>
        other is FieldError fieldError &&
        base.Equals(fieldError) &&
        string.Equals(PropertyName, fieldError.PropertyName, StringComparison.Ordinal) &&
        string.Equals(Rule, fieldError.Rule, StringComparison.Ordinal) &&
        AreParametersEqual(Parameters, fieldError.Parameters);

    public override int GetHashCode() =>
        HashCode.Combine(
            base.GetHashCode(),
            StringComparer.Ordinal.GetHashCode(PropertyName),
            StringComparer.Ordinal.GetHashCode(Rule),
            ComputeParametersHashCode(Parameters));

    private static string BuildCode(string propertyName, string rule)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(propertyName);
        ArgumentException.ThrowIfNullOrWhiteSpace(rule);
        return $"{propertyName}.{rule}";
    }
}
