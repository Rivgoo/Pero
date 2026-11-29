using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;

namespace Pero.Testing.Shared.Assertions;

/// <summary>
/// Fluent assertion helpers for verifying Railway-Oriented <see cref="Result"/> and <see cref="Result{TValue}"/> contracts.
/// </summary>
public static class ResultAssertions
{
    public static void AssertSuccess(this Result result, string? because = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        string reason = result.IsFailure
            ? $"Expected Result.Ok(), but failed with [{result.Error.Code}] ({result.Error.ErrorType}): {result.Error.Description}"
            : because ?? string.Empty;

        result.IsSuccess.Should().BeTrue(reason);
        result.IsFailure.Should().BeFalse();
        result.Error.Should().BeNull();
    }

    public static TValue AssertSuccess<TValue>(this Result<TValue> result, string? because = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ((Result)result).AssertSuccess(because);
        return result.Value;
    }

    public static Error AssertFailure(
        this Result result,
        ErrorType expectedType,
        string? expectedCode = null)
    {
        ArgumentNullException.ThrowIfNull(result);

        result.IsFailure.Should().BeTrue("expected Result to be a failure");
        result.IsSuccess.Should().BeFalse();
        result.Error.Should().NotBeNull();

        Error error = result.Error!;
        error.ErrorType.Should().Be(expectedType);

        if (!string.IsNullOrWhiteSpace(expectedCode))
            error.Code.Should().Be(expectedCode);

        return error;
    }

    public static void AssertValidationFailure(this Result result, params string[] expectedPropertyNames)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(expectedPropertyNames);

        Error rootError = result.AssertFailure(ErrorType.Validation);

        if (rootError is FieldError singleField)
        {
            expectedPropertyNames.Should().ContainSingle()
                .Which.Should().Be(singleField.PropertyName);
            return;
        }

        ValidationError validation = rootError.Should().BeOfType<ValidationError>().Subject;
        string[] actualProperties = validation.Errors
            .OfType<FieldError>()
            .Select(static f => f.PropertyName)
            .ToArray();

        actualProperties.Should().Contain(expectedPropertyNames);
    }
}
