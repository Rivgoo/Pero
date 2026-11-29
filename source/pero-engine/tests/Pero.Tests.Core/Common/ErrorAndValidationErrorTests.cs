using System.Globalization;
using Pero.Core.Common.Errors;

namespace Pero.Tests.Core.Common;

public sealed class ErrorAndValidationErrorTests
{
    public static TheoryData<ErrorType, Func<string, string, Error>> PlainFactories => new()
    {
        { ErrorType.Failure, Error.Failure },
        { ErrorType.NotFound, Error.NotFound },
        { ErrorType.Validation, Error.Validation },
        { ErrorType.Conflict, Error.Conflict },
        { ErrorType.Format, Error.Format },
        { ErrorType.NotInitialized, Error.NotInitialized },
        { ErrorType.ResourceUnavailable, Error.ResourceUnavailable },
        { ErrorType.Timeout, Error.Timeout },
        { ErrorType.Cancelled, Error.Cancelled }
    };

    public static TheoryData<ErrorType, Func<string, string, object[], Error>> ArgsFactories => new()
    {
        { ErrorType.Failure, Error.Failure },
        { ErrorType.NotFound, Error.NotFound },
        { ErrorType.Validation, Error.Validation },
        { ErrorType.Conflict, Error.Conflict },
        { ErrorType.Format, Error.Format },
        { ErrorType.NotInitialized, Error.NotInitialized },
        { ErrorType.ResourceUnavailable, Error.ResourceUnavailable },
        { ErrorType.Timeout, Error.Timeout },
        { ErrorType.Cancelled, Error.Cancelled }
    };

    public static TheoryData<ErrorType, Func<string, string, IReadOnlyDictionary<string, object>, Error>> ParamFactories => new()
    {
        { ErrorType.Failure, Error.Failure },
        { ErrorType.NotFound, Error.NotFound },
        { ErrorType.Validation, Error.Validation },
        { ErrorType.Conflict, Error.Conflict },
        { ErrorType.Format, Error.Format },
        { ErrorType.NotInitialized, Error.NotInitialized },
        { ErrorType.ResourceUnavailable, Error.ResourceUnavailable },
        { ErrorType.Timeout, Error.Timeout },
        { ErrorType.Cancelled, Error.Cancelled }
    };

    [Theory]
    [MemberData(nameof(PlainFactories))]
    public void PlainFactory_CreatesExpectedErrorTypeWithNullParameters(
        ErrorType expectedType,
        Func<string, string, Error> factory)
    {
        Error error = factory("Sample.Code", "Sample description");

        error.Code.Should().Be("Sample.Code");
        error.Description.Should().Be("Sample description");
        error.ErrorType.Should().Be(expectedType);
        error.Parameters.Should().BeNull();
    }

    [Theory]
    [MemberData(nameof(ArgsFactories))]
    public void ArgsFactory_FormatsWithInvariantCulture(
        ErrorType expectedType,
        Func<string, string, object[], Error> factory)
    {
        CultureInfo previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("uk-UA");
            Error error = factory("Sample.Args", "Value={0}, Count={1}", [12.5d, 3]);

            error.ErrorType.Should().Be(expectedType);
            error.Description.Should().Be("Value=12.5, Count=3");
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
        }
    }

    [Theory]
    [MemberData(nameof(ParamFactories))]
    public void ParametersFactory_DefensivelyCopiesParameters(
        ErrorType expectedType,
        Func<string, string, IReadOnlyDictionary<string, object>, Error> factory)
    {
        var source = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["key"] = "value"
        };

        Error error = factory("Sample.Params", "With params", source);
        source["key"] = "mutated";
        source["extra"] = 42;

        error.ErrorType.Should().Be(expectedType);
        error.Parameters.Should().NotBeNull();
        error.Parameters!.Should().HaveCount(1);
        error.Parameters!["key"].Should().Be("value");
    }

    [Fact]
    public void ArgsFactory_WhenFormatPlaceholderIsMalformed_FallsBackToRawTemplate()
    {
        Error error = Error.Validation("Format.Safe", "Broken {99} placeholder", ["arg0"]);
        error.Description.Should().Be("Broken {99} placeholder");
    }

    [Fact]
    public void ParametersFactory_WhenEmptyDictionary_NormalizesParametersToNull()
    {
        Error error = Error.Failure("Empty.Params", "Desc", new Dictionary<string, object>());
        error.Parameters.Should().BeNull();
    }

    [Fact]
    public void ErrorEquality_ComparesTypeAndCodeRegardlessOfDescription()
    {
        Error a = Error.NotFound("Lexicon.Missing", "First wording");
        Error b = Error.NotFound("Lexicon.Missing", "Second wording");
        Error diffType = Error.Validation("Lexicon.Missing", "First wording");
        Error diffCode = Error.NotFound("Lexicon.Other", "First wording");

        a.Equals(b).Should().BeTrue();
        (a == b).Should().BeTrue();
        (a != diffType).Should().BeTrue();
        a.GetHashCode().Should().Be(b.GetHashCode());
        a.Equals(diffType).Should().BeFalse();
        a.Equals(diffCode).Should().BeFalse();
        a.Equals((object?)b).Should().BeTrue();
        a.Equals((object?)null).Should().BeFalse();
        a?.ToString()!.Should().Be("Lexicon.Missing: First wording (Type: NotFound)");
    }

    [Fact]
    public void FieldError_FormatsCodeAndComparesParametersOrderIndependently()
    {
        var paramsA = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["min"] = 1,
            ["max"] = 10
        };
        var paramsB = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["max"] = 10,
            ["min"] = 1
        };
        var paramsC = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["min"] = 2,
            ["max"] = 10
        };

        var fieldA = new FieldError("MaxDistance", ValidationRuleCodes.OutOfRange, "Out of range", paramsA);
        var fieldB = new FieldError("MaxDistance", ValidationRuleCodes.OutOfRange, "Different text", paramsB);
        var fieldC = new FieldError("MaxDistance", ValidationRuleCodes.OutOfRange, "Out of range", paramsC);
        Error baseEquiv = Error.Validation($"MaxDistance.{ValidationRuleCodes.OutOfRange}", "Out of range");

        fieldA.Code.Should().Be("MaxDistance.OutOfRange");
        fieldA.PropertyName.Should().Be("MaxDistance");
        fieldA.Rule.Should().Be(ValidationRuleCodes.OutOfRange);
        fieldA.ErrorType.Should().Be(ErrorType.Validation);

        fieldA.Equals(fieldB).Should().BeTrue();
        fieldA.GetHashCode().Should().Be(fieldB.GetHashCode());
        fieldA.Equals(fieldC).Should().BeFalse();
        fieldA.Equals(baseEquiv).Should().BeFalse();
    }

    [Fact]
    public void ValidationError_RejectsEmptyOrNullContainingCollections_AndComparesInOrder()
    {
        Action actEmpty = () => ValidationError.FromErrors([]);
        Action actWithNull = () => ValidationError.FromErrors([null!]);

        actEmpty.Should().ThrowExactly<ArgumentException>();
        actWithNull.Should().ThrowExactly<ArgumentException>();

        var err1 = new FieldError("FieldA", ValidationRuleCodes.NotEmpty, "A");
        var err2 = new FieldError("FieldB", ValidationRuleCodes.MustBePositive, "B");

        var v1 = ValidationError.FromErrors([err1, err2]);
        var v2 = new ValidationError([err1, err2]);
        var vReversed = new ValidationError([err2, err1]);

        v1.Code.Should().Be("Validation.General");
        v1.ErrorType.Should().Be(ErrorType.Validation);
        v1.Errors.Should().HaveCount(2);
        v1.Equals(v2).Should().BeTrue();
        v1.GetHashCode().Should().Be(v2.GetHashCode());
        v1.Equals(vReversed).Should().BeFalse();
    }

    [Fact]
    public void ValidationRuleCodes_AllConstantsAreNonEmptyAndUnique()
    {
        string[] codes =
        [
            ValidationRuleCodes.NotEmpty,
            ValidationRuleCodes.MinLength,
            ValidationRuleCodes.MaxLength,
            ValidationRuleCodes.Length,
            ValidationRuleCodes.Regex,
            ValidationRuleCodes.NotEqual,
            ValidationRuleCodes.Equal,
            ValidationRuleCodes.AllowedValues,
            ValidationRuleCodes.OutOfRange,
            ValidationRuleCodes.MustBePositive,
            ValidationRuleCodes.MustBeNonNegative,
            ValidationRuleCodes.MustBeFinite,
            ValidationRuleCodes.MustBeUnique,
            ValidationRuleCodes.InvalidFormat,
            ValidationRuleCodes.UnsupportedVersion
        ];

        codes.Should().AllSatisfy(static c => c.Should().NotBeNullOrWhiteSpace());
        codes.Should().OnlyHaveUniqueItems();
    }
}
