using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Tests.Languages.Uk_UA.Components.Morphosyntax;

public sealed class MorphBitmaskCodecTests
{
    [Fact]
    public void Pack_EncodesAllGrammaticalDimensionsAndQualityFlagsLosslessly()
    {
        var nounTag = new UkMorphologyTag(
            PartOfSpeech.Noun,
            GrammarCase.Locative,
            GrammarGender.Neuter,
            GrammarNumber.Singular,
            GrammarAnimacy.Inanimate,
            features: GrammarFeatures.Rare | GrammarFeatures.Orthography92);

        PackedUkTag packedNoun = MorphBitmaskCodec.Pack(nounTag);
        packedNoun.Pos.Should().Be(PartOfSpeech.Noun);
        packedNoun.Cases.Should().Be(CaseMask.Locative);
        packedNoun.Gender.Should().Be(GenderMask.Neuter);
        packedNoun.Number.Should().Be(NumberMask.Singular);
        packedNoun.Animacy.Should().Be(AnimacyMask.Inanimate);
        packedNoun.IsUninflected.Should().BeFalse();
        packedNoun.IsInfinitive.Should().BeFalse();
        packedNoun.IsRareOrAlt.Should().BeTrue();
        packedNoun.IsOrthography92.Should().BeTrue();
        MorphBitmaskCodec.ComputeQualityTier(packedNoun).Should().Be(2);

        PackedUkTag packedInf = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, aspect: GrammarAspect.Imperfective));
        packedInf.IsInfinitive.Should().BeTrue();
        packedInf.IsFiniteVerb.Should().BeFalse();

        PackedUkTag packedFinite = MorphBitmaskCodec.Pack(
            new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Plural, tense: GrammarTense.Present, person: GrammarPerson.Third));
        packedFinite.IsInfinitive.Should().BeFalse();
        packedFinite.IsFiniteVerb.Should().BeTrue();
        packedFinite.Tense.Should().Be(TenseMask.Present);
        packedFinite.Person.Should().Be(PersonMask.Third);

        PackedUkTag packedUninfl = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Uninflected, GrammarGender.Neuter, GrammarNumber.Singular));
        packedUninfl.IsUninflected.Should().BeTrue();
        packedUninfl.Cases.Should().Be(CaseMask.AllInflected);
    }

    [Fact]
    public void UnifyAdjectiveNoun_EnforcesCaseNumberSingularGenderPluralNeutralityAndAccusativeAnimacy()
    {
        PackedUkTag femNomAdj = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular));
        PackedUkTag mascNomAdj = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular));
        PackedUkTag femNomNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular));
        PackedUkTag uninflNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Uninflected, GrammarGender.Neuter, GrammarNumber.Singular));

        MorphBitmaskCodec.UnifyAdjectiveNoun(femNomAdj, femNomNoun).Should().BeTrue();
        MorphBitmaskCodec.UnifyAdjectiveNoun(mascNomAdj, femNomNoun).Should().BeFalse();
        MorphBitmaskCodec.UnifyAdjectiveNoun(mascNomAdj, uninflNoun).Should().BeTrue();

        // Plural gender neutrality
        PackedUkTag pluralAdj = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Nominative, GrammarGender.None, GrammarNumber.Plural));
        PackedUkTag pluralNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Plural));
        MorphBitmaskCodec.UnifyAdjectiveNoun(pluralAdj, pluralNoun).Should().BeTrue();

        // Accusative Masculine Singular Animacy concord ("нового студента" vs "новий стіл")
        PackedUkTag accAnimAdj = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate));
        PackedUkTag accInanimAdj = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Inanimate));
        PackedUkTag accAnimNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate));
        PackedUkTag accInanimNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Inanimate));
        PackedUkTag accUnanimNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Unspecified));

        MorphBitmaskCodec.UnifyAdjectiveNoun(accAnimAdj, accAnimNoun).Should().BeTrue();
        MorphBitmaskCodec.UnifyAdjectiveNoun(accInanimAdj, accAnimNoun).Should().BeFalse();
        MorphBitmaskCodec.UnifyAdjectiveNoun(accAnimAdj, accInanimNoun).Should().BeFalse();
        MorphBitmaskCodec.UnifyAdjectiveNoun(accInanimAdj, accInanimNoun).Should().BeTrue();
        MorphBitmaskCodec.UnifyAdjectiveNoun(accAnimAdj, accUnanimNoun).Should().BeTrue("unanim nouns accept both animate and inanimate accusative");
        MorphBitmaskCodec.UnifyAdjectiveNoun(accInanimAdj, accUnanimNoun).Should().BeTrue();
    }

    [Fact]
    public void UnifySubjectVerb_EnforcesNumberPastGenderAndPresentFuturePerson()
    {
        PackedUkTag femSgNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular));
        PackedUkTag plNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, number: GrammarNumber.Plural));
        PackedUkTag pastMascVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Masculine, number: GrammarNumber.Singular, tense: GrammarTense.Past));
        PackedUkTag pastFemVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Feminine, number: GrammarNumber.Singular, tense: GrammarTense.Past));
        PackedUkTag pres3SgVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.Third));
        PackedUkTag pres3PlVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Plural, tense: GrammarTense.Present, person: GrammarPerson.Third));
        PackedUkTag pres1SgVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, number: GrammarNumber.Singular, tense: GrammarTense.Present, person: GrammarPerson.First));

        MorphBitmaskCodec.UnifySubjectVerb(femSgNoun, pastFemVerb).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(femSgNoun, pastMascVerb).Should().BeFalse();
        MorphBitmaskCodec.UnifySubjectVerb(plNoun, pres3PlVerb).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(plNoun, pres3SgVerb).Should().BeFalse();
        MorphBitmaskCodec.UnifySubjectVerb(femSgNoun, pres1SgVerb).Should().BeFalse("noun subject requires 3rd person");

        var pronYa = new PronounSubjectInfo("я", GrammarPerson.First, GrammarNumber.Singular, GrammarGender.None, GrammarCase.Nominative);
        var pronVona = new PronounSubjectInfo("вона", GrammarPerson.Third, GrammarNumber.Singular, GrammarGender.Feminine, GrammarCase.Nominative);
        PackedUkTag pastNeutVerb = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Verb, gender: GrammarGender.Neuter, number: GrammarNumber.Singular, tense: GrammarTense.Past));

        MorphBitmaskCodec.UnifySubjectVerb(default, pres1SgVerb, pronYa).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(default, pres3SgVerb, pronYa).Should().BeFalse();
        MorphBitmaskCodec.UnifySubjectVerb(default, pastMascVerb, pronYa).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(default, pastFemVerb, pronYa).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(default, pastNeutVerb, pronYa).Should().BeFalse();
        MorphBitmaskCodec.UnifySubjectVerb(default, pastFemVerb, pronVona).Should().BeTrue();
        MorphBitmaskCodec.UnifySubjectVerb(default, pastMascVerb, pronVona).Should().BeFalse();
    }

    [Fact]
    public void UnifyPrepositionNumeralAndInfinitiveSuffixHelpers_ValidateAccurately()
    {
        PackedUkTag genNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Plural));
        PackedUkTag nomNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Feminine, GrammarNumber.Singular));

        MorphBitmaskCodec.UnifyPrepositionCase(genNoun, CaseMask.Genitive).Should().BeTrue();
        MorphBitmaskCodec.UnifyPrepositionCase(nomNoun, CaseMask.Genitive).Should().BeFalse();

        MorphBitmaskCodec.UnifyNumeralNoun(genNoun, CaseMask.Genitive, NumberMask.Plural).Should().BeTrue();
        MorphBitmaskCodec.UnifyNumeralNoun(nomNoun, CaseMask.Genitive, NumberMask.Plural).Should().BeFalse();

        // Lemma gender fallback on plural nouns without explicit gender tag
        PackedUkTag genderlessPlNoun = MorphBitmaskCodec.Pack(new UkMorphologyTag(PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.None, GrammarNumber.Plural));
        MorphBitmaskCodec.UnifyNumeralNoun(genderlessPlNoun, CaseMask.Nominative, NumberMask.Plural, GenderMask.Feminine, GenderMask.Masculine).Should().BeFalse();
        MorphBitmaskCodec.UnifyNumeralNoun(genderlessPlNoun, CaseMask.Nominative, NumberMask.Plural, GenderMask.Masculine | GenderMask.Neuter, GenderMask.Masculine).Should().BeTrue();

        MorphBitmaskCodec.IsStandardInfinitiveForm("читати".AsSpan()).Should().BeTrue();
        MorphBitmaskCodec.IsStandardInfinitiveForm("вчитися".AsSpan()).Should().BeTrue();
        MorphBitmaskCodec.IsStandardInfinitiveForm("дивитись".AsSpan()).Should().BeTrue();
        MorphBitmaskCodec.IsStandardInfinitiveForm("зроблено".AsSpan()).Should().BeFalse();

        CaseMask roundTrip = MorphBitmaskCodec.ToCaseMask(MorphBitmaskCodec.FromCaseMask(CaseMask.Genitive | CaseMask.Locative));
        roundTrip.Should().Be(CaseMask.Genitive | CaseMask.Locative);
    }
}
