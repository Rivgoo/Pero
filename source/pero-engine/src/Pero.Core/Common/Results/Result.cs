using System.Diagnostics.CodeAnalysis;
using Pero.Core.Common.Errors;

namespace Pero.Core.Common.Results;

/// <summary>
/// Represents the outcome of an operation without a return payload.
/// </summary>
public class Result
{
    private static readonly Result _cachedOk = new();

    protected Result()
    {
        IsSuccess = true;
        Error = null;
    }

    protected Result(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        IsSuccess = false;
        Error = error;
    }

    protected Result(bool isSuccess, Error? error)
    {
        if (!isSuccess)
            ArgumentNullException.ThrowIfNull(error);

        if (isSuccess && error is not null)
            throw new ArgumentException("Error must be null for a successful result.", nameof(error));

        IsSuccess = isSuccess;
        Error = error;
    }

    [MemberNotNullWhen(true, nameof(Error))]
    public bool IsFailure => !IsSuccess;

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess { get; }

    public Error? Error { get; }

    public static implicit operator Result(Error error) => Bad(error);

    public static Result Ok() => _cachedOk;

    public static Result Bad(Error error) => new(error);

    public Result<TValue> ToFailure<TValue>()
    {
        if (!IsFailure)
            throw new InvalidOperationException("Cannot convert a successful Result to a failed Result<TValue>.");

        return Result<TValue>.Bad(Error);
    }
}
