using System.Collections.ObjectModel;
using System.Globalization;
using Pero.Core.Common.Guards;

namespace Pero.Core.Common.Errors;

/// <summary>
/// Represents an immutable, structured domain error suitable for Railway-Oriented Programming.
/// </summary>
public class Error : IEquatable<Error>
{
    protected Error(
        string code,
        string description,
        ErrorType errorType,
        IReadOnlyDictionary<string, object>? parameters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentNullException.ThrowIfNull(description);
        Guard.DefinedEnum(errorType);

        Code = code;
        Description = description;
        ErrorType = errorType;
        Parameters = parameters is { Count: > 0 }
            ? new ReadOnlyDictionary<string, object>(new Dictionary<string, object>(parameters, StringComparer.Ordinal))
            : null;
    }

    public string Code { get; }
    public string Description { get; }
    public ErrorType ErrorType { get; }
    public IReadOnlyDictionary<string, object>? Parameters { get; }

    public static Error Failure(string code, string description) => new(code, description, ErrorType.Failure);
    public static Error NotFound(string code, string description) => new(code, description, ErrorType.NotFound);
    public static Error Validation(string code, string description) => new(code, description, ErrorType.Validation);
    public static Error Conflict(string code, string description) => new(code, description, ErrorType.Conflict);
    public static Error Format(string code, string description) => new(code, description, ErrorType.Format);
    public static Error NotInitialized(string code, string description) => new(code, description, ErrorType.NotInitialized);
    public static Error ResourceUnavailable(string code, string description) => new(code, description, ErrorType.ResourceUnavailable);
    public static Error Timeout(string code, string description) => new(code, description, ErrorType.Timeout);
    public static Error Cancelled(string code, string description) => new(code, description, ErrorType.Cancelled);

    public static Error Failure(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Failure, args);

    public static Error NotFound(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.NotFound, args);

    public static Error Validation(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Validation, args);

    public static Error Conflict(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Conflict, args);

    public static Error Format(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Format, args);

    public static Error NotInitialized(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.NotInitialized, args);

    public static Error ResourceUnavailable(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.ResourceUnavailable, args);

    public static Error Timeout(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Timeout, args);

    public static Error Cancelled(string code, string description, params object[] args) =>
        CreateFormatted(code, description, ErrorType.Cancelled, args);

    public static Error Failure(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Failure, parameters);

    public static Error NotFound(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.NotFound, parameters);

    public static Error Validation(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Validation, parameters);

    public static Error Conflict(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Conflict, parameters);

    public static Error Format(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Format, parameters);

    public static Error NotInitialized(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.NotInitialized, parameters);

    public static Error ResourceUnavailable(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.ResourceUnavailable, parameters);

    public static Error Timeout(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Timeout, parameters);

    public static Error Cancelled(string code, string description, IReadOnlyDictionary<string, object> parameters) =>
        new(code, description, ErrorType.Cancelled, parameters);

    public virtual bool Equals(Error? other) =>
        other is not null &&
        GetType() == other.GetType() &&
        ErrorType == other.ErrorType &&
        string.Equals(Code, other.Code, StringComparison.Ordinal);

    public override bool Equals(object? obj) => obj is Error other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(GetType(), Code, ErrorType);

    public static bool operator ==(Error? left, Error? right) => Equals(left, right);

    public static bool operator !=(Error? left, Error? right) => !Equals(left, right);

    public override string ToString() => $"{Code}: {Description} (Type: {ErrorType})";

    protected static bool AreParametersEqual(
        IReadOnlyDictionary<string, object>? left,
        IReadOnlyDictionary<string, object>? right)
    {
        if (ReferenceEquals(left, right))
            return true;

        if (left is null || right is null || left.Count != right.Count)
            return false;

        foreach (var (key, leftValue) in left)
            if (!right.TryGetValue(key, out object? rightValue) || !Equals(leftValue, rightValue))
                return false;

        return true;
    }

    protected static int ComputeParametersHashCode(IReadOnlyDictionary<string, object>? parameters)
    {
        if (parameters is null || parameters.Count == 0)
            return 0;

        int xorHash = 0;
        foreach (var (key, value) in parameters)
            xorHash ^= HashCode.Combine(StringComparer.Ordinal.GetHashCode(key), value);

        return xorHash;
    }

    private static Error CreateFormatted(string code, string template, ErrorType errorType, object[]? args)
    {
        if (args is null || args.Length == 0)
            return new Error(code, template, errorType);

        string formatted;
        try
        {
            formatted = string.Format(CultureInfo.InvariantCulture, template, args);
        }
        catch (FormatException)
        {
            formatted = template;
        }

        return new Error(code, formatted, errorType);
    }
}
