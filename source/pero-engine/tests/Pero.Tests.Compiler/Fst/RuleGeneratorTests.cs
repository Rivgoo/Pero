using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Formats.Dictionary;
using Pero.Testing.Shared.Assertions;
using Pero.Tools.Compiler.Models;
using Pero.Tools.Compiler.Services;

namespace Pero.Tests.Compiler.Fst;

public sealed class RuleGeneratorTests
{
    [Theory]
    [InlineData("книга", "книга", 0, "", 1)]
    [InlineData("книгу", "книга", 1, "а", 2)]
    [InlineData("читатимуть", "читати", 4, "", 3)]
    [InlineData("був", "бути", 1, "ти", 4)]
    [InlineData("я", "ми", 1, "ми", 5)]
    public void GenerateAndApply_RoundTripsValidFormLemmaPairs(
        string form,
        string lemma,
        byte expectedCut,
        string expectedSuffix,
        ushort tagId)
    {
        Result<MorphologyRule> stringResult = RuleGenerator.Generate(form, lemma, tagId);
        Result<MorphologyRule> spanResult = RuleGenerator.Generate(form.AsSpan(), lemma.AsSpan(), tagId);

        MorphologyRule rule = stringResult.AssertSuccess();
        spanResult.AssertSuccess().Should().Be(rule);

        rule.CutLength.Should().Be(expectedCut);
        rule.AddSuffix.Should().Be(expectedSuffix);
        rule.TagId.Should().Be(tagId);
        RuleGenerator.Apply(form, rule).Should().Be(lemma);
    }

    [Fact]
    public void Generate_BoundaryCutAndSuffixLengths255PassWhile256Fail()
    {
        string exactCutForm = "p" + new string('a', FstFormatConstants.MaxCutLength);
        MorphologyRule maxCutRule = RuleGenerator.Generate(exactCutForm, "p", 1).AssertSuccess();
        maxCutRule.CutLength.Should().Be(255);
        RuleGenerator.Apply(exactCutForm, maxCutRule).Should().Be("p");

        string overCutForm = "p" + new string('a', FstFormatConstants.MaxCutLength + 1);
        RuleGenerator.Generate(overCutForm, "p", 1).AssertFailure(ErrorType.Format, "Compiler.CutLengthExceeded");

        string exactSuffixLemma = "p" + new string('б', FstFormatConstants.MaxSuffixLength);
        MorphologyRule maxSuffixRule = RuleGenerator.Generate("p", exactSuffixLemma, 1).AssertSuccess();
        maxSuffixRule.AddSuffix.Length.Should().Be(255);
        RuleGenerator.Apply("p", maxSuffixRule).Should().Be(exactSuffixLemma);

        string overSuffixLemma = "p" + new string('б', FstFormatConstants.MaxSuffixLength + 1);
        RuleGenerator.Generate("p", overSuffixLemma, 1).AssertFailure(ErrorType.Format, "Compiler.SuffixLengthExceeded");
    }

    [Fact]
    public void Generate_ValidSurrogatePairsPassWhileUnpairedSurrogatesFail()
    {
        MorphologyRule validSurrogateRule = RuleGenerator.Generate("word", "word🚀", 1).AssertSuccess();
        RuleGenerator.Apply("word", validSurrogateRule).Should().Be("word🚀");

        RuleGenerator.Generate("word", "word\uD800", 1).AssertFailure(ErrorType.Format, "Compiler.UnpairedSurrogateInSuffix");
        RuleGenerator.Generate("word", "word\uDC00", 1).AssertFailure(ErrorType.Format, "Compiler.UnpairedSurrogateInSuffix");
        RuleGenerator.Generate("word", "word\uD800x", 1).AssertFailure(ErrorType.Format, "Compiler.UnpairedSurrogateInSuffix");
    }

    [Fact]
    public void Apply_WhenCutLengthExceedsFormLength_ReturnsFormUnchanged()
    {
        var oversizedRule = new MorphologyRule(10, "а", 1);
        RuleGenerator.Apply("кіт", oversizedRule).Should().Be("кіт");
    }

    [Fact]
    public void GenerateAndApply_EmptyOrNullArguments_ThrowExpectedExceptions()
    {
        ((Action)(() => RuleGenerator.Generate("", "lemma", 1))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => RuleGenerator.Generate("form", "", 1))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => RuleGenerator.Generate(ReadOnlySpan<char>.Empty, "lemma".AsSpan(), 1))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => RuleGenerator.Generate("form".AsSpan(), ReadOnlySpan<char>.Empty, 1))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => RuleGenerator.Apply(null!, new MorphologyRule(0, "", 0)))).Should().ThrowExactly<ArgumentNullException>();
    }
}
