using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;

namespace Pero.Core.Common.Guards;

/// <summary>
/// Protects domain value objects, aggregates, and runtime boundaries from invalid inputs and invariant violations.
/// </summary>
public static class Guard
{
    public static void NotNull<T>(
        [NotNull] T? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentNullException.ThrowIfNull(value, paramName);

    public static void NotNullOrWhiteSpace(
        [NotNull] string? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentException.ThrowIfNullOrWhiteSpace(value, paramName);

    public static void NotNullOrEmpty(
        [NotNull] string? value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentException.ThrowIfNullOrEmpty(value, paramName);

    public static void MaxLength(
        string? value,
        int maxLength,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxLength);

        if (value is not null)
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value.Length, maxLength, paramName);
    }

    public static void NotEmpty(
        Guid value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value == Guid.Empty)
            throw new ArgumentException("Guid value cannot be empty.", paramName);
    }

    public static void NotNullOrEmpty<T>(
        [NotNull] IReadOnlyCollection<T>? collection,
        [CallerArgumentExpression(nameof(collection))] string? paramName = null)
    {
        ArgumentNullException.ThrowIfNull(collection, paramName);

        if (collection.Count == 0)
            throw new ArgumentException("Collection cannot be empty.", paramName);
    }

    public static void Positive(
        TimeSpan value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(paramName, value, "Duration must be strictly greater than zero.");
    }

    public static void NonNegative(
        TimeSpan value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (value < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(paramName, value, "Duration cannot be negative.");
    }

    public static void Positive(
        int value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);

    public static void NonNegative(
        int value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);

    public static void Positive(
        long value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);

    public static void NonNegative(
        long value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);

    public static void Positive(
        float value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        Finite(value, paramName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);
    }

    public static void NonNegative(
        float value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        Finite(value, paramName);
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
    }

    public static void Positive(
        double value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        Finite(value, paramName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);
    }

    public static void NonNegative(
        double value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        Finite(value, paramName);
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);
    }

    public static void Positive(
        decimal value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value, paramName);

    public static void NonNegative(
        decimal value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null) =>
        ArgumentOutOfRangeException.ThrowIfNegative(value, paramName);

    public static void Finite(
        float value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite (neither NaN nor Infinity).");
    }

    public static void Finite(
        double value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
    {
        if (!double.IsFinite(value))
            throw new ArgumentOutOfRangeException(paramName, value, "Value must be finite (neither NaN nor Infinity).");
    }

    public static void InRange<T>(
        T value,
        T min,
        T max,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where T : IComparable<T>
    {
        if (min.CompareTo(max) > 0)
            throw new ArgumentException($"Minimum bound ({min}) cannot exceed maximum bound ({max}).", nameof(min));

        if (value.CompareTo(min) < 0 || value.CompareTo(max) > 0)
            throw new ArgumentOutOfRangeException(paramName, value, $"Value must be between {min} and {max}.");
    }

    public static void DefinedEnum<TEnum>(
        TEnum value,
        [CallerArgumentExpression(nameof(value))] string? paramName = null)
        where TEnum : struct, Enum
    {
        if (!Enum.IsDefined(value))
            throw new ArgumentOutOfRangeException(paramName, value, $"Undefined {typeof(TEnum).Name} value.");
    }

    public static void IsTrue([DoesNotReturnIf(false)] bool condition, string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        if (!condition)
            throw new InvalidOperationException(message);
    }
}
