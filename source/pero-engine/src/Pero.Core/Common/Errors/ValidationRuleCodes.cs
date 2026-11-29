namespace Pero.Core.Common.Errors;

/// <summary>
/// Standardized validation rule identifiers used in <see cref="FieldError"/> instances.
/// </summary>
public static class ValidationRuleCodes
{
    public const string NotEmpty = "NotEmpty";
    public const string MinLength = "MinLength";
    public const string MaxLength = "MaxLength";
    public const string Length = "Length";
    public const string Regex = "Regex";
    public const string NotEqual = "NotEqual";
    public const string Equal = "Equal";
    public const string AllowedValues = "AllowedValues";
    public const string OutOfRange = "OutOfRange";
    public const string MustBePositive = "MustBePositive";
    public const string MustBeNonNegative = "MustBeNonNegative";
    public const string MustBeFinite = "MustBeFinite";
    public const string MustBeUnique = "MustBeUnique";
    public const string InvalidFormat = "InvalidFormat";
    public const string UnsupportedVersion = "UnsupportedVersion";
}
