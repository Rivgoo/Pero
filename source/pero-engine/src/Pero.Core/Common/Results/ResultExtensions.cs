using Pero.Core.Common.Errors;

namespace Pero.Core.Common.Results;

/// <summary>
/// Functional Railway-Oriented Programming combinators for <see cref="Result"/> and <see cref="Result{TValue}"/>.
/// </summary>
public static class ResultExtensions
{
    public static T Match<T>(this Result result, Func<T> onSuccess, Func<Error, T> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsFailure ? onFailure(result.Error) : onSuccess();
    }

    public static T Match<T, TValue>(
        this Result<TValue> result,
        Func<TValue, T> onSuccess,
        Func<Error, T> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsFailure ? onFailure(result.Error) : onSuccess(result.Value);
    }

    public static Task<T> MatchAsync<T>(
        this Result result,
        Func<Task<T>> onSuccess,
        Func<Error, Task<T>> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsFailure ? onFailure(result.Error) : onSuccess();
    }

    public static Task<T> MatchAsync<T, TValue>(
        this Result<TValue> result,
        Func<TValue, Task<T>> onSuccess,
        Func<Error, Task<T>> onFailure)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return result.IsFailure ? onFailure(result.Error) : onSuccess(result.Value);
    }

    public static Result<TOut> Map<TIn, TOut>(this Result<TIn> result, Func<TIn, TOut> mapper)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(mapper);

        return result.IsFailure
            ? Result<TOut>.Bad(result.Error)
            : Result<TOut>.Ok(mapper(result.Value));
    }

    public static async Task<Result<TOut>> MapAsync<TIn, TOut>(
        this Result<TIn> result,
        Func<TIn, Task<TOut>> mapper)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(mapper);

        if (result.IsFailure)
            return Result<TOut>.Bad(result.Error);

        return Result<TOut>.Ok(await mapper(result.Value).ConfigureAwait(false));
    }

    public static Result<TOut> Bind<TIn, TOut>(this Result<TIn> result, Func<TIn, Result<TOut>> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailure ? Result<TOut>.Bad(result.Error) : binder(result.Value);
    }

    public static Result Bind<TIn>(this Result<TIn> result, Func<TIn, Result> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailure ? Result.Bad(result.Error) : binder(result.Value);
    }

    public static Task<Result<TOut>> BindAsync<TIn, TOut>(
        this Result<TIn> result,
        Func<TIn, Task<Result<TOut>>> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailure
            ? Task.FromResult(Result<TOut>.Bad(result.Error))
            : binder(result.Value);
    }

    public static Task<Result> BindAsync<TIn>(
        this Result<TIn> result,
        Func<TIn, Task<Result>> binder)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(binder);

        return result.IsFailure
            ? Task.FromResult(Result.Bad(result.Error))
            : binder(result.Value);
    }

    public static Result<TValue> Ensure<TValue>(
        this Result<TValue> result,
        Func<TValue, bool> predicate,
        Error error)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(error);

        if (result.IsFailure)
            return result;

        return predicate(result.Value) ? result : Result<TValue>.Bad(error);
    }

    public static async Task<Result<TValue>> EnsureAsync<TValue>(
        this Result<TValue> result,
        Func<TValue, Task<bool>> predicate,
        Error error)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(predicate);
        ArgumentNullException.ThrowIfNull(error);

        if (result.IsFailure)
            return result;

        return await predicate(result.Value).ConfigureAwait(false)
            ? result
            : Result<TValue>.Bad(error);
    }

    public static Result<TValue> Tap<TValue>(this Result<TValue> result, Action<TValue> action)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(action);

        if (result.IsSuccess)
            action(result.Value);

        return result;
    }

    public static async Task<Result<TValue>> TapAsync<TValue>(
        this Result<TValue> result,
        Func<TValue, Task> action)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(action);

        if (result.IsSuccess)
            await action(result.Value).ConfigureAwait(false);

        return result;
    }

    public static Result OnFailure(this Result result, Action<Error> handler)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(handler);

        if (result.IsFailure)
            handler(result.Error);

        return result;
    }

    public static async Task<Result> OnFailureAsync(this Result result, Func<Error, Task> handler)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(handler);

        if (result.IsFailure)
            await handler(result.Error).ConfigureAwait(false);

        return result;
    }

    public static Result Combine(params Result[] results)
    {
        ArgumentNullException.ThrowIfNull(results);

        List<Error>? failures = null;
        foreach (var result in results)
        {
            if (result is null || result.IsSuccess)
                continue;

            failures ??= [];
            if (result.Error is ValidationError validationError)
                failures.AddRange(validationError.Errors);
            else
                failures.Add(result.Error);
        }

        if (failures is null || failures.Count == 0)
            return Result.Ok();

        return failures.Count == 1
            ? Result.Bad(failures[0])
            : Result.Bad(ValidationError.FromErrors(failures));
    }
}
