using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;

namespace Pero.Tests.Core.Common;

public sealed class ResultTests
{
    private sealed class CustomResult : Result
    {
        public CustomResult(bool isSuccess, Error? error)
            : base(isSuccess, error)
        {
        }
    }

    [Fact]
    public void ResultOk_ReturnsCachedSingleton()
    {
        Result first = Result.Ok();
        Result second = Result.Ok();

        ReferenceEquals(first, second).Should().BeTrue();
        first.IsSuccess.Should().BeTrue();
        first.IsFailure.Should().BeFalse();
        first.Error.Should().BeNull();
    }

    [Fact]
    public void ResultBad_AndImplicitErrorConversion_StoreError()
    {
        Error err = Error.NotFound("Item.Missing", "Missing item");
        Result viaMethod = Result.Bad(err);
        Result viaImplicit = err;

        viaMethod.IsFailure.Should().BeTrue();
        viaMethod.IsSuccess.Should().BeFalse();
        viaMethod.Error.Should().BeSameAs(err);
        viaImplicit.Error.Should().BeSameAs(err);

        Action nullBad = () => Result.Bad(null!);
        nullBad.Should().ThrowExactly<ArgumentNullException>();
    }

    [Fact]
    public void ToFailure_ConvertsBadResultAndThrowsOnOk()
    {
        Error err = Error.Conflict("State.Conflict", "Conflict");
        Result bad = Result.Bad(err);

        Result<int> converted = bad.ToFailure<int>();
        converted.IsFailure.Should().BeTrue();
        converted.Error.Should().BeSameAs(err);

        Action okConvert = () => Result.Ok().ToFailure<int>();
        okConvert.Should().ThrowExactly<InvalidOperationException>();
    }

    [Fact]
    public void ProtectedConstructor_EnforcesSuccessErrorInvariant()
    {
        Error err = Error.Failure("X", "Y");

        ((Action)(() => _ = new CustomResult(true, err)))
            .Should().ThrowExactly<ArgumentException>().WithParameterName("error");

        ((Action)(() => _ = new CustomResult(false, null)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("error");

        var ok = new CustomResult(true, null);
        ok.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public void ResultOfT_SupportsOkBadTryGetValueToResultAndImplicitConversions()
    {
        Result<string> ok = "hello";
        ok.IsSuccess.Should().BeTrue();
        ok.Value.Should().Be("hello");
        ok.TryGetValue(out string? extracted).Should().BeTrue();
        extracted.Should().Be("hello");
        ReferenceEquals(ok.ToResult(), Result.Ok()).Should().BeTrue();

        Error err = Error.Validation("Val.Bad", "Bad value");
        Result<string> bad = err;
        bad.IsFailure.Should().BeTrue();
        bad.TryGetValue(out string? missing).Should().BeFalse();
        missing.Should().BeNull();
        bad.ToResult().Error.Should().BeSameAs(err);

        Action readFailedValue = () => _ = bad.Value;
        readFailedValue.Should().ThrowExactly<InvalidOperationException>();
    }
}
