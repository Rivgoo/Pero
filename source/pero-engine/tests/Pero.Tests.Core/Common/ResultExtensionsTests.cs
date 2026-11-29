using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Core.Common;

public sealed class ResultExtensionsTests
{
    [Fact]
    public void Match_InvokesCorrectBranchWithoutExecutingOppositeTrack()
    {
        bool successCalled = false;
        bool failureCalled = false;

        string okOutput = Result.Ok().Match(
            () => { successCalled = true; return "ok"; },
            _ => { failureCalled = true; return "bad"; });

        okOutput.Should().Be("ok");
        successCalled.Should().BeTrue();
        failureCalled.Should().BeFalse();

        Result<int> failed = Error.NotFound("N", "Missing");
        int failOutput = failed.Match(
            static val => val * 2,
            static _ => -1);

        failOutput.Should().Be(-1);
    }

    [Fact]
    public async Task MatchAsync_InvokesMatchingAsyncBranch()
    {
        Result<int> ok = 21;
        int okResult = await ok.MatchAsync(
            static v => Task.FromResult(v * 2),
            static _ => Task.FromResult(0));

        okResult.Should().Be(42);

        Result failed = Error.Failure("F", "Fail");
        string failResult = await failed.MatchAsync(
            static () => Task.FromResult("ok"),
            static e => Task.FromResult(e.Code));

        failResult.Should().Be("F");
    }

    [Fact]
    public async Task MapAndMapAsync_TransformOnSuccessAndShortCircuitOnFailure()
    {
        Result<int> ok = 10;
        Result<string> mapped = ok.Map(static x => string.Create(CultureInfo.InvariantCulture, $"#{x}"));
        mapped.AssertSuccess().Should().Be("#10");

        Error err = Error.Format("Fmt", "Bad");
        Result<int> bad = err;
        bool mapperInvoked = false;

        Result<string> mappedBad = await bad.MapAsync(v =>
        {
            mapperInvoked = true;
            return Task.FromResult(v.ToString(CultureInfo.InvariantCulture));
        });

        mapperInvoked.Should().BeFalse();
        mappedBad.AssertFailure(ErrorType.Format, "Fmt");
    }

    [Fact]
    public async Task BindAndBindAsync_ChainResultsAndShortCircuitErrors()
    {
        Result<int> start = 5;
        Result<int> chained = start
            .Bind(static x => Result<int>.Ok(x + 3))
            .Bind(static x => x > 10 ? Result<int>.Ok(x) : Error.Validation("TooSmall", "Small"));

        chained.AssertFailure(ErrorType.Validation, "TooSmall");

        Result nonGenericBound = await Result<int>.Ok(7).BindAsync(static v =>
            Task.FromResult(v == 7 ? Result.Ok() : Result.Bad(Error.Failure("X", "Y"))));

        nonGenericBound.AssertSuccess();

        bool asyncBinderCalled = false;
        Result<int> failedStart = Error.Cancelled("Cancel", "Cancelled");
        Result<string> skipped = await failedStart.BindAsync(_ =>
        {
            asyncBinderCalled = true;
            return Task.FromResult(Result<string>.Ok("never"));
        });

        asyncBinderCalled.Should().BeFalse();
        skipped.AssertFailure(ErrorType.Cancelled, "Cancel");
    }

    [Fact]
    public async Task EnsureAndEnsureAsync_EvaluatePredicateOnlyOnSuccess()
    {
        Error ruleErr = Error.Validation("MustBePositive", "Negative");

        Result<int> passed = Result<int>.Ok(4).Ensure(static x => x > 0, ruleErr);
        passed.AssertSuccess().Should().Be(4);

        Result<int> rejected = Result<int>.Ok(-2).Ensure(static x => x > 0, ruleErr);
        rejected.AssertFailure(ErrorType.Validation, "MustBePositive");

        bool predicateCalled = false;
        Result<int> alreadyFailed = Error.NotFound("Missing", "Missing");
        Result<int> preserved = await alreadyFailed.EnsureAsync(_ =>
        {
            predicateCalled = true;
            return Task.FromResult(true);
        }, ruleErr);

        predicateCalled.Should().BeFalse();
        preserved.AssertFailure(ErrorType.NotFound, "Missing");
    }

    [Fact]
    public async Task TapAndOnFailure_TriggerSideEffectsOnlyOnMatchingTrack()
    {
        int tapCount = 0;
        int failCount = 0;

        Result<int> ok = Result<int>.Ok(9).Tap(_ => tapCount++);
        ok.AssertSuccess().Should().Be(9);
        tapCount.Should().Be(1);

        await ok.TapAsync(_ =>
        {
            tapCount++;
            return Task.CompletedTask;
        });
        tapCount.Should().Be(2);

        Result okBase = Result.Ok().OnFailure(_ => failCount++);
        okBase.AssertSuccess();
        failCount.Should().Be(0);

        Result badBase = Result.Bad(Error.Timeout("T", "Timeout"));
        await badBase.OnFailureAsync(_ =>
        {
            failCount++;
            return Task.CompletedTask;
        });
        failCount.Should().Be(1);
    }

    [Fact]
    public void Combine_AggregatesErrorsFlatteningValidationErrors()
    {
        ResultExtensions.Combine().AssertSuccess();
        ResultExtensions.Combine(Result.Ok(), null!, Result.Ok()).AssertSuccess();

        Error single = Error.Conflict("Dup", "Duplicate");
        Error singleOut = ResultExtensions.Combine(Result.Ok(), Result.Bad(single)).AssertFailure(ErrorType.Conflict, "Dup");
        singleOut.Should().BeSameAs(single);

        var f1 = new FieldError("A", ValidationRuleCodes.NotEmpty, "A empty");
        var f2 = new FieldError("B", ValidationRuleCodes.MustBePositive, "B <= 0");
        var nestedValidation = ValidationError.FromErrors([f1, f2]);
        Error f3 = Error.Format("C", "Bad C");

        Error combinedError = ResultExtensions.Combine(Result.Bad(nestedValidation), Result.Bad(f3))
            .AssertFailure(ErrorType.Validation, "Validation.General");

        ValidationError validation = combinedError.Should().BeOfType<ValidationError>().Subject;
        validation.Errors.Should().Equal(f1, f2, f3);
    }
}
