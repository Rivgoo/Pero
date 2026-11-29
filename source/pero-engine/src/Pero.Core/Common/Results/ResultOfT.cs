using System.Diagnostics.CodeAnalysis;
using Pero.Core.Common.Errors;

namespace Pero.Core.Common.Results;

/// <summary>
/// Represents the outcome of an operation that yields a strongly-typed <typeparamref name="TValue"/> upon success.
/// </summary>
public sealed class Result<TValue> : Result
{
    private readonly TValue? _value;

    private Result(TValue value)
        : base() =>
        _value = value;

    private Result(Error error)
        : base(error) =>
        _value = default;

    public TValue Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Cannot access Value of a failed Result.");

    public bool TryGetValue([MaybeNullWhen(false)] out TValue value)
    {
        if (IsSuccess)
        {
            value = _value!;
            return true;
        }

        value = default;
        return false;
    }

    public Result ToResult() => IsSuccess ? Result.Ok() : Result.Bad(Error);

    public static implicit operator Result<TValue>(Error error) => Bad(error);

    public static implicit operator Result<TValue>(TValue value) => Ok(value);

    public static Result<TValue> Ok(TValue value) => new(value);

    public static new Result<TValue> Bad(Error error) => new(error);
}
