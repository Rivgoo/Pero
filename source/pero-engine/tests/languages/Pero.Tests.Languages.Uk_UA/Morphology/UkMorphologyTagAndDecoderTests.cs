using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Morphology;

public sealed class UkMorphologyTagAndDecoderTests
{
    [Fact]
    public void UkMorphologyTag_ImplementsValueEqualityAndDistinctHashCodes()
    {
        var nounA = new UkMorphologyTag(
            PartOfSpeech.Noun,
            GrammarCase.Genitive,
            GrammarGender.Feminine,
            GrammarNumber.Singular,
            GrammarAnimacy.Inanimate,
            features: GrammarFeatures.Orthography19);

        var nounB = new UkMorphologyTag(
            PartOfSpeech.Noun,
            GrammarCase.Genitive,
            GrammarGender.Feminine,
            GrammarNumber.Singular,
            GrammarAnimacy.Inanimate,
            features: GrammarFeatures.Orthography19);

        var differentCase = new UkMorphologyTag(
            PartOfSpeech.Noun,
            GrammarCase.Locative,
            GrammarGender.Feminine,
            GrammarNumber.Singular,
            GrammarAnimacy.Inanimate,
            features: GrammarFeatures.Orthography19);

        typeof(UkMorphologyTag).Namespace.Should().Be("Pero.Languages.Uk_UA.Models.Morphology");
        nounA.Equals(nounA).Should().BeTrue();
        nounA.Equals(nounB).Should().BeTrue();
        nounA.Equals((object)nounB).Should().BeTrue();
        nounA.GetHashCode().Should().Be(nounB.GetHashCode());
        nounA.Equals(differentCase).Should().BeFalse();
        nounA.Equals((object)"other").Should().BeFalse();

        UkMorphologyTag? nullTag = null;
        nounA.Equals(nullTag).Should().BeFalse();
    }

    [Fact]
    public void Decode_ValidBlob_DecodesAllFieldsAndInternsIdenticalFlyweights()
    {
        byte[] blob = new byte[30]; // 3 tags: index 0 and 2 identical, index 1 distinct

        WriteTag(blob.AsSpan(0, 10), PartOfSpeech.Verb, GrammarCase.None, GrammarGender.None, GrammarNumber.Plural,
            GrammarAnimacy.None, GrammarAspect.Imperfective, GrammarTense.Present, GrammarPerson.Third, GrammarFeatures.Rare);

        WriteTag(blob.AsSpan(10, 10), PartOfSpeech.Noun, GrammarCase.Vocative, GrammarGender.Masculine, GrammarNumber.Singular,
            GrammarAnimacy.Animate, GrammarAspect.None, GrammarTense.None, GrammarPerson.None, GrammarFeatures.Abbreviation | GrammarFeatures.Orthography19);

        WriteTag(blob.AsSpan(20, 10), PartOfSpeech.Verb, GrammarCase.None, GrammarGender.None, GrammarNumber.Plural,
            GrammarAnimacy.None, GrammarAspect.Imperfective, GrammarTense.Present, GrammarPerson.Third, GrammarFeatures.Rare);

        var decoder = new UkMorphologyDecoder();
        UkMorphologyTag[] tags = decoder.Decode(blob).AssertSuccess();

        tags.Should().HaveCount(3);
        ReferenceEquals(tags[0], tags[2]).Should().BeTrue("identical 10-byte records must reuse the interned flyweight instance");
        ReferenceEquals(tags[0], tags[1]).Should().BeFalse();

        tags[0].PartOfSpeech.Should().Be(PartOfSpeech.Verb);
        tags[0].Aspect.Should().Be(GrammarAspect.Imperfective);
        tags[0].Tense.Should().Be(GrammarTense.Present);
        tags[0].Person.Should().Be(GrammarPerson.Third);
        tags[0].Features.Should().Be(GrammarFeatures.Rare);

        tags[1].Case.Should().Be(GrammarCase.Vocative);
        tags[1].Animacy.Should().Be(GrammarAnimacy.Animate);
        tags[1].Features.Should().Be(GrammarFeatures.Abbreviation | GrammarFeatures.Orthography19);

        decoder.Decode(ReadOnlySpan<byte>.Empty).AssertSuccess().Should().BeEmpty();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(11)]
    public void Decode_InvalidByteAlignment_ReturnsCorruptedBinaryError(int length)
    {
        var decoder = new UkMorphologyDecoder();
        decoder.Decode(new byte[length]).AssertFailure(ErrorType.Format, "Format.CorruptedBinary");
    }

    private static void WriteTag(
        Span<byte> dest,
        PartOfSpeech pos,
        GrammarCase grammarCase,
        GrammarGender gender,
        GrammarNumber number,
        GrammarAnimacy animacy,
        GrammarAspect aspect,
        GrammarTense tense,
        GrammarPerson person,
        GrammarFeatures features)
    {
        dest[0] = (byte)pos;
        dest[1] = (byte)grammarCase;
        dest[2] = (byte)gender;
        dest[3] = (byte)number;
        dest[4] = (byte)animacy;
        dest[5] = (byte)aspect;
        dest[6] = (byte)tense;
        dest[7] = (byte)person;
        BinaryPrimitives.WriteUInt16LittleEndian(dest.Slice(8, 2), (ushort)features);
    }
}
