using Pero.Core.Common.Errors;
using Pero.Formats.Dictionary;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Languages.Uk_UA.Tools.Console.Services;
using Pero.Testing.Shared.Assertions;

namespace Pero.Tests.Languages.Uk_UA.Tools.Console.Services;

public sealed class UkMorphologyCompilerPluginTests
{
    private static readonly string[] _posValues =
        ["noun", "verb", "adj", "adv", "prep", "conj", "part", "intj"];

    private static readonly string[] _caseValues =
        ["", ":v_naz", ":v_rod", ":v_dav", ":v_zna", ":v_oru", ":v_mis", ":v_kly", ":nv", ":ns"];

    private static readonly string[] _genderValues = ["", ":m", ":f", ":n"];
    private static readonly string[] _numberValues = ["", ":s", ":p"];
    private static readonly string[] _animValues = ["", ":anim", ":inanim", ":unanim"];
    private static readonly string[] _aspectValues = ["", ":perf", ":imperf"];
    private static readonly string[] _tenseValues = ["", ":past", ":pres", ":futr"];
    private static readonly string[] _personValues = ["", ":1", ":2", ":3"];

    [Fact]
    public void GetOrAddTagId_WhenBlankOrNull_ReturnsValidationError()
    {
        var plugin = new UkMorphologyCompilerPlugin();

        plugin.GetOrAddTagId(string.Empty).AssertFailure(ErrorType.Validation, "Compiler.EmptyMorphologyTag");
        plugin.GetOrAddTagId("   \t").AssertFailure(ErrorType.Validation, "Compiler.EmptyMorphologyTag");
        plugin.TagCount.Should().Be(0);
    }

    [Fact]
    public void SerializeTags_WhenEmpty_ReturnsEmptyByteArray()
    {
        var plugin = new UkMorphologyCompilerPlugin();

        byte[] blob = plugin.SerializeTags().AssertSuccess();
        blob.Should().BeEmpty();
    }

    [Fact]
    public void GetOrAddTagId_DeduplicatesEquivalentTagsRegardlessOfModifierOrder()
    {
        var plugin = new UkMorphologyCompilerPlugin();

        ushort first = plugin.GetOrAddTagId("noun:anim:m:v_rod:s:rare:up19").AssertSuccess();
        ushort duplicate = plugin.GetOrAddTagId("noun:up19:s:v_rod:m:rare:anim").AssertSuccess();
        ushort implicitSingular = plugin.GetOrAddTagId("noun:anim:m:v_rod:rare:up19").AssertSuccess();
        ushort unknownPos = plugin.GetOrAddTagId("custom_pos:unknown_modifier").AssertSuccess();

        first.Should().Be(0);
        duplicate.Should().Be(first);
        implicitSingular.Should().Be(first, "VESUM omits :s when gender (:m/:f/:n) is present");
        unknownPos.Should().Be(1);
        plugin.TagCount.Should().Be(2);
    }

    [Fact]
    public void GetOrAddTagId_ThenSerializeTags_RoundTripsAllPosCasesGendersNumbersAnimacyAspectsTensesPersonsAndFeatures()
    {
        var plugin = new UkMorphologyCompilerPlugin();

        string[] inputs =
        [
            "noun:anim:m:v_naz:s:abbr:bad:subst",
            "verb:imperf:pres:1:s:rare:coll",
            "adj:f:v_rod:s:arch:slang:alt",
            "adv:vulg:obsc",
            "prep:up92",
            "conj:up19",
            "part:var",
            "intj",
            "numr:n:v_dav:p:inanim",
            "pron:v_zna:unanim:2",
            "noninfl:v_oru:futr:3",
            "onomat:v_mis:past:perf",
            "noun:v_kly",
            "noun:nv",
            "noun:ns",
            "noun:anim:m:v_rod:nv:prop:fname",
            "adj:m:v_zna:ranim",
            "adj:p:v_zna:rinanim",
            "advp:perf",
            "verb:perf:past:f",
            "unknown_tag"
        ];

        foreach (string raw in inputs)
            plugin.GetOrAddTagId(raw).AssertSuccess();

        byte[] serialized = plugin.SerializeTags().AssertSuccess();
        serialized.Length.Should().Be(inputs.Length * 10);

        var decoder = new UkMorphologyDecoder();
        UkMorphologyTag[] decoded = decoder.Decode(serialized).AssertSuccess();
        decoded.Should().HaveCount(inputs.Length);

        decoded[0].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Noun, GrammarCase.Nominative, GrammarGender.Masculine, GrammarNumber.Singular,
            GrammarAnimacy.Animate, features: GrammarFeatures.Abbreviation | GrammarFeatures.Bad | GrammarFeatures.Substandard));

        decoded[1].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Verb, GrammarCase.None, GrammarGender.None, GrammarNumber.Singular,
            GrammarAnimacy.None, GrammarAspect.Imperfective, GrammarTense.Present, GrammarPerson.First,
            GrammarFeatures.Rare | GrammarFeatures.Colloquial));

        decoded[2].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Adjective, GrammarCase.Genitive, GrammarGender.Feminine, GrammarNumber.Singular,
            features: GrammarFeatures.Archaic | GrammarFeatures.Slang | GrammarFeatures.Alternative));

        decoded[3].PartOfSpeech.Should().Be(PartOfSpeech.Adverb);
        decoded[3].Features.Should().Be(GrammarFeatures.Vulgar | GrammarFeatures.Obscene);

        decoded[4].PartOfSpeech.Should().Be(PartOfSpeech.Preposition);
        decoded[4].Features.Should().Be(GrammarFeatures.Orthography92);

        decoded[5].PartOfSpeech.Should().Be(PartOfSpeech.Conjunction);
        decoded[5].Features.Should().Be(GrammarFeatures.Orthography19);

        decoded[6].PartOfSpeech.Should().Be(PartOfSpeech.Particle);
        decoded[6].Features.Should().Be(GrammarFeatures.Variant);

        decoded[7].PartOfSpeech.Should().Be(PartOfSpeech.Interjection);

        decoded[8].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Numeral, GrammarCase.Dative, GrammarGender.Neuter, GrammarNumber.Plural, GrammarAnimacy.Inanimate));

        decoded[9].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Pronoun, GrammarCase.Accusative, animacy: GrammarAnimacy.Unspecified, person: GrammarPerson.Second));

        decoded[10].Should().Be(new UkMorphologyTag(
            PartOfSpeech.NonInflected, GrammarCase.Instrumental, tense: GrammarTense.Future, person: GrammarPerson.Third));

        decoded[11].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Onomatopoeia, GrammarCase.Locative, aspect: GrammarAspect.Perfective, tense: GrammarTense.Past));

        decoded[12].Case.Should().Be(GrammarCase.Vocative);
        decoded[13].Case.Should().Be(GrammarCase.Uninflected);
        decoded[14].Case.Should().Be(GrammarCase.PluraliaTantum);

        // VESUM-specific fidelity assertions
        decoded[15].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Noun, GrammarCase.Genitive, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate));
        decoded[16].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.Masculine, GrammarNumber.Singular, GrammarAnimacy.Animate));
        decoded[17].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Adjective, GrammarCase.Accusative, GrammarGender.None, GrammarNumber.Plural, GrammarAnimacy.Inanimate));
        decoded[18].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Adverb, aspect: GrammarAspect.Perfective));
        decoded[19].Should().Be(new UkMorphologyTag(
            PartOfSpeech.Verb, gender: GrammarGender.Feminine, number: GrammarNumber.Singular, aspect: GrammarAspect.Perfective, tense: GrammarTense.Past));
        decoded[20].PartOfSpeech.Should().Be(PartOfSpeech.Unknown);
    }

    [Fact]
    public void GetOrAddTagId_Enforces65535TagLimitWhileAllowingExistingTagLookups()
    {
        var plugin = new UkMorphologyCompilerPlugin();
        string lastCandidate = string.Empty;

        foreach (string pos in _posValues)
        {
            foreach (string c in _caseValues)
            {
                foreach (string g in _genderValues)
                {
                    foreach (string n in _numberValues)
                    {
                        foreach (string a in _animValues)
                        {
                            foreach (string asp in _aspectValues)
                            {
                                foreach (string t in _tenseValues)
                                {
                                    foreach (string p in _personValues)
                                    {
                                        string tag = $"{pos}{c}{g}{n}{a}{asp}{t}{p}";
                                        if (plugin.TagCount < FstFormatConstants.MaxRulesCount)
                                        {
                                            plugin.GetOrAddTagId(tag).AssertSuccess();
                                            continue;
                                        }

                                        lastCandidate = tag;
                                        goto LimitReached;
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

    LimitReached:
        plugin.TagCount.Should().Be(FstFormatConstants.MaxRulesCount);

        // Existing tag still resolves cleanly at capacity
        plugin.GetOrAddTagId("noun").AssertSuccess().Should().Be(0);

        // Brand-new tag exceeding capacity fails cleanly with TagLimitExceeded
        plugin.GetOrAddTagId(lastCandidate)
            .AssertFailure(ErrorType.Format, "Compiler.TagLimitExceeded");
    }
}
