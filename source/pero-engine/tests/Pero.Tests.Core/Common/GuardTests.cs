using Pero.Core.Common.Errors;
using Pero.Core.Common.Guards;

namespace Pero.Tests.Core.Common;

public sealed class GuardTests
{
    [Fact]
    public void NotNull_WhenValuePresent_DoesNotThrow()
    {
        object instance = new();
        Action act = () => Guard.NotNull(instance);
        act.Should().NotThrow();
    }

    [Fact]
    public void NotNull_WhenNull_ThrowsArgumentNullExceptionWithParamName()
    {
        string? missingValue = null;
        Action act = () => Guard.NotNull(missingValue);
        act.Should().ThrowExactly<ArgumentNullException>().WithParameterName(nameof(missingValue));
    }

    [Theory]
    [InlineData(null, typeof(ArgumentNullException))]
    [InlineData("", typeof(ArgumentException))]
    [InlineData("   \t\n", typeof(ArgumentException))]
    public void NotNullOrWhiteSpace_WhenInvalid_ThrowsExpectedException(string? candidate, Type expectedException)
    {
        Action act = () => Guard.NotNullOrWhiteSpace(candidate);
        act.Should().Throw<ArgumentException>()
            .Where(ex => ex.GetType() == expectedException && ex.ParamName == nameof(candidate));
    }

    [Fact]
    public void NotNullOrWhiteSpace_WhenValid_DoesNotThrow()
    {
        Action act = () => Guard.NotNullOrWhiteSpace("pero");
        act.Should().NotThrow();
    }

    [Fact]
    public void NotNullOrEmpty_String_WhenEmptyOrNull_Throws()
    {
        string? nullStr = null;
        string emptyStr = string.Empty;

        Action actNull = () => Guard.NotNullOrEmpty(nullStr);
        Action actEmpty = () => Guard.NotNullOrEmpty(emptyStr);

        actNull.Should().ThrowExactly<ArgumentNullException>().WithParameterName(nameof(nullStr));
        actEmpty.Should().ThrowExactly<ArgumentException>().WithParameterName(nameof(emptyStr));
    }

    [Fact]
    public void NotNullOrEmpty_Collection_ValidatesNullAndEmpty()
    {
        IReadOnlyCollection<int>? nullCollection = null;
        int[] emptyCollection = [];
        int[] validCollection = [1, 2];

        Action actNull = () => Guard.NotNullOrEmpty(nullCollection);
        Action actEmpty = () => Guard.NotNullOrEmpty(emptyCollection);
        Action actValid = () => Guard.NotNullOrEmpty(validCollection);

        actNull.Should().ThrowExactly<ArgumentNullException>().WithParameterName(nameof(nullCollection));
        actEmpty.Should().ThrowExactly<ArgumentException>().WithParameterName(nameof(emptyCollection));
        actValid.Should().NotThrow();
    }

    [Fact]
    public void MaxLength_HandlesNullExactBoundaryExceededAndInvalidMax()
    {
        string? nullValue = null;
        string exactValue = "abcd";
        string tooLongValue = "abcde";

        ((Action)(() => Guard.MaxLength(nullValue, 4))).Should().NotThrow();
        ((Action)(() => Guard.MaxLength(exactValue, 4))).Should().NotThrow();
        ((Action)(() => Guard.MaxLength(tooLongValue, 4)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(tooLongValue));
        ((Action)(() => Guard.MaxLength("a", 0)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("maxLength");
    }

    [Fact]
    public void NotEmpty_Guid_RejectsEmptyAndAcceptsNonEmpty()
    {
        Guid emptyGuid = Guid.Empty;
        Guid validGuid = Guid.NewGuid();

        ((Action)(() => Guard.NotEmpty(emptyGuid)))
            .Should().ThrowExactly<ArgumentException>().WithParameterName(nameof(emptyGuid));
        ((Action)(() => Guard.NotEmpty(validGuid))).Should().NotThrow();
    }

    [Fact]
    public void PositiveAndNonNegative_TimeSpan_EnforceBounds()
    {
        TimeSpan zero = TimeSpan.Zero;
        TimeSpan negative = TimeSpan.FromMilliseconds(-1);
        TimeSpan positive = TimeSpan.FromMilliseconds(1);

        ((Action)(() => Guard.Positive(positive))).Should().NotThrow();
        ((Action)(() => Guard.Positive(zero))).Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(zero));
        ((Action)(() => Guard.Positive(negative))).Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(negative));

        ((Action)(() => Guard.NonNegative(zero))).Should().NotThrow();
        ((Action)(() => Guard.NonNegative(positive))).Should().NotThrow();
        ((Action)(() => Guard.NonNegative(negative))).Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(negative));
    }

    [Fact]
    public void PositiveAndNonNegative_IntegerLongAndDecimal_EnforceBounds()
    {
        ((Action)(() => Guard.Positive(1))).Should().NotThrow();
        ((Action)(() => Guard.Positive(0))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => Guard.NonNegative(0))).Should().NotThrow();
        ((Action)(() => Guard.NonNegative(-1))).Should().ThrowExactly<ArgumentOutOfRangeException>();

        ((Action)(() => Guard.Positive(1L))).Should().NotThrow();
        ((Action)(() => Guard.Positive(0L))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => Guard.NonNegative(0L))).Should().NotThrow();
        ((Action)(() => Guard.NonNegative(-1L))).Should().ThrowExactly<ArgumentOutOfRangeException>();

        ((Action)(() => Guard.Positive(0.01m))).Should().NotThrow();
        ((Action)(() => Guard.Positive(0m))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => Guard.NonNegative(0m))).Should().NotThrow();
        ((Action)(() => Guard.NonNegative(-0.01m))).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.1f)]
    [InlineData(0f)]
    public void Positive_Float_RejectsNonPositiveAndNonFinite(float value)
    {
        Action act = () => Guard.Positive(value);
        act.Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(value));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(-0.1d)]
    public void NonNegative_Double_RejectsNegativeAndNonFinite(double value)
    {
        Action act = () => Guard.NonNegative(value);
        act.Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(value));
    }

    [Fact]
    public void Finite_FloatAndDouble_AcceptFiniteValuesAndRejectNonFinite()
    {
        ((Action)(() => Guard.Finite(0f))).Should().NotThrow();
        ((Action)(() => Guard.Finite(-42.5d))).Should().NotThrow();
        ((Action)(() => Guard.Finite(float.NaN))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => Guard.Finite(double.PositiveInfinity))).Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void InRange_ValidatesInvertedBoundsAndBoundaries()
    {
        ((Action)(() => Guard.InRange(0, 0, 10))).Should().NotThrow();
        ((Action)(() => Guard.InRange(10, 0, 10))).Should().NotThrow();
        ((Action)(() => Guard.InRange(-1, 0, 10))).Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => Guard.InRange(11, 0, 10))).Should().ThrowExactly<ArgumentOutOfRangeException>();

        int min = 10;
        int max = 1;
        ((Action)(() => Guard.InRange(5, min, max)))
            .Should().ThrowExactly<ArgumentException>().WithParameterName(nameof(min));
    }

    [Fact]
    public void DefinedEnum_AcceptsValidAndRejectsUndefined()
    {
        ErrorType undefined = (ErrorType)999;

        ((Action)(() => Guard.DefinedEnum(ErrorType.Format))).Should().NotThrow();
        ((Action)(() => Guard.DefinedEnum(undefined)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName(nameof(undefined));
    }

    [Fact]
    public void IsTrue_ThrowsInvalidOperationWhenFalseAndValidatesMessage()
    {
        ((Action)(() => Guard.IsTrue(true, "Invariant satisfied"))).Should().NotThrow();
        ((Action)(() => Guard.IsTrue(false, "Invariant broken")))
            .Should().ThrowExactly<InvalidOperationException>().WithMessage("Invariant broken");
        ((Action)(() => Guard.IsTrue(true, " ")))
            .Should().ThrowExactly<ArgumentException>().WithParameterName("message");
    }
}
