using System.Buffers.Binary;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Formats.Dictionary;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Tools.Compiler.Contracts;
using Pero.Tools.Compiler.Errors;

namespace Pero.Languages.Uk_UA.Tools.Console.Services;

/// <summary>
/// Parses VESUM morphological tag strings into deduplicated <see cref="UkMorphologyTag"/> entries
/// and serializes them into compact 10-byte little-endian records matching <see cref="UkMorphologyDecoder"/>.
/// Implements VESUM tag conventions: infers <see cref="GrammarNumber.Singular"/> from gender markers when
/// <c>:p</c> is absent, maps <c>advp</c> and <c>ranim</c>/<c>rinanim</c>, and preserves primary grammatical cases
/// when secondary <c>:nv</c>/<c>:ns</c> markers appear.
/// </summary>
public sealed class UkMorphologyCompilerPlugin : IMorphologyCompilerPlugin
{
    private const char TagSeparator = ':';
    private const int SerializedTagSizeBytes = 10;

    private readonly Dictionary<UkMorphologyTag, ushort> _registry = [];
    private readonly List<UkMorphologyTag> _tagsets = [];

    public int TagCount => _tagsets.Count;

    public Result<ushort> GetOrAddTagId(string tagString)
    {
        if (string.IsNullOrWhiteSpace(tagString))
            return Error.Validation("Compiler.EmptyMorphologyTag", "Morphological tag string cannot be empty.");

        UkMorphologyTag tag = ParseTag(tagString);
        if (_registry.TryGetValue(tag, out ushort existingId))
            return Result<ushort>.Ok(existingId);

        if (_tagsets.Count >= FstFormatConstants.MaxRulesCount)
            return CompilerErrors.TagLimitExceeded(FstFormatConstants.MaxRulesCount);

        ushort newId = checked((ushort)_tagsets.Count);
        _registry[tag] = newId;
        _tagsets.Add(tag);
        return Result<ushort>.Ok(newId);
    }

    public Result<byte[]> SerializeTags()
    {
        if (_tagsets.Count == 0)
            return Result<byte[]>.Ok([]);

        byte[] buffer = new byte[checked(_tagsets.Count * SerializedTagSizeBytes)];
        for (int i = 0; i < _tagsets.Count; i++)
        {
            UkMorphologyTag t = _tagsets[i];
            int offset = i * SerializedTagSizeBytes;

            buffer[offset] = (byte)t.PartOfSpeech;
            buffer[offset + 1] = (byte)t.Case;
            buffer[offset + 2] = (byte)t.Gender;
            buffer[offset + 3] = (byte)t.Number;
            buffer[offset + 4] = (byte)t.Animacy;
            buffer[offset + 5] = (byte)t.Aspect;
            buffer[offset + 6] = (byte)t.Tense;
            buffer[offset + 7] = (byte)t.Person;
            BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(offset + 8, 2), (ushort)t.Features);
        }

        return Result<byte[]>.Ok(buffer);
    }

    private static UkMorphologyTag ParseTag(string tagString)
    {
        string[] parts = tagString.Split(TagSeparator);
        if (parts.Length == 0)
            return new UkMorphologyTag(PartOfSpeech.Unknown);

        PartOfSpeech pos = ParsePartOfSpeech(parts[0]);
        GrammarCase caseType = GrammarCase.None;
        GrammarGender gender = GrammarGender.None;
        GrammarNumber number = GrammarNumber.None;
        GrammarAnimacy animacy = GrammarAnimacy.None;
        GrammarAspect aspect = GrammarAspect.None;
        GrammarTense tense = GrammarTense.None;
        GrammarPerson person = GrammarPerson.None;
        GrammarFeatures features = GrammarFeatures.None;

        for (int i = 1; i < parts.Length; i++)
        {
            string part = parts[i];

            if (TryParseCase(part, out GrammarCase parsedCase))
            {
                if (caseType == GrammarCase.None ||
                    parsedCase is not (GrammarCase.Uninflected or GrammarCase.PluraliaTantum))
                {
                    caseType = parsedCase;
                }
            }
            else if (TryParseGender(part, out GrammarGender parsedGender))
            {
                gender = parsedGender;
            }
            else if (TryParseNumber(part, out GrammarNumber parsedNumber))
            {
                number = parsedNumber;
            }
            else if (TryParseAnimacy(part, out GrammarAnimacy parsedAnimacy))
            {
                animacy = parsedAnimacy;
            }
            else if (TryParseAspect(part, out GrammarAspect parsedAspect))
            {
                aspect = parsedAspect;
            }
            else if (TryParseTense(part, out GrammarTense parsedTense))
            {
                tense = parsedTense;
            }
            else if (TryParsePerson(part, out GrammarPerson parsedPerson))
            {
                person = parsedPerson;
            }
            else if (TryParseFeature(part, out GrammarFeatures parsedFeature))
            {
                features |= parsedFeature;
            }
        }

        // In VESUM, singular nouns/adjectives/pronouns/numerals/past-tense verbs encode singularity via gender (:m/:f/:n) without explicit :s.
        if (number == GrammarNumber.None &&
            gender != GrammarGender.None &&
            pos is PartOfSpeech.Noun or PartOfSpeech.Adjective or PartOfSpeech.Pronoun or PartOfSpeech.Numeral or PartOfSpeech.Verb)
        {
            number = GrammarNumber.Singular;
        }

        return new UkMorphologyTag(pos, caseType, gender, number, animacy, aspect, tense, person, features);
    }

    private static PartOfSpeech ParsePartOfSpeech(string tag) => tag switch
    {
        "noun" => PartOfSpeech.Noun,
        "verb" => PartOfSpeech.Verb,
        "adj" => PartOfSpeech.Adjective,
        "adv" => PartOfSpeech.Adverb,
        "advp" => PartOfSpeech.Adverb,
        "prep" => PartOfSpeech.Preposition,
        "conj" => PartOfSpeech.Conjunction,
        "part" => PartOfSpeech.Particle,
        "intj" => PartOfSpeech.Interjection,
        "numr" => PartOfSpeech.Numeral,
        "pron" => PartOfSpeech.Pronoun,
        "noninfl" => PartOfSpeech.NonInflected,
        "onomat" => PartOfSpeech.Onomatopoeia,
        _ => PartOfSpeech.Unknown
    };

    private static bool TryParseCase(string tag, out GrammarCase result)
    {
        result = tag switch
        {
            "v_naz" => GrammarCase.Nominative,
            "v_rod" => GrammarCase.Genitive,
            "v_dav" => GrammarCase.Dative,
            "v_zna" => GrammarCase.Accusative,
            "v_oru" => GrammarCase.Instrumental,
            "v_mis" => GrammarCase.Locative,
            "v_kly" => GrammarCase.Vocative,
            "nv" => GrammarCase.Uninflected,
            "ns" => GrammarCase.PluraliaTantum,
            _ => GrammarCase.None
        };

        return result != GrammarCase.None;
    }

    private static bool TryParseGender(string tag, out GrammarGender result)
    {
        result = tag switch
        {
            "m" => GrammarGender.Masculine,
            "f" => GrammarGender.Feminine,
            "n" => GrammarGender.Neuter,
            _ => GrammarGender.None
        };

        return result != GrammarGender.None;
    }

    private static bool TryParseNumber(string tag, out GrammarNumber result)
    {
        result = tag switch
        {
            "s" => GrammarNumber.Singular,
            "p" => GrammarNumber.Plural,
            _ => GrammarNumber.None
        };

        return result != GrammarNumber.None;
    }

    private static bool TryParseAnimacy(string tag, out GrammarAnimacy result)
    {
        result = tag switch
        {
            "anim" or "ranim" => GrammarAnimacy.Animate,
            "inanim" or "rinanim" => GrammarAnimacy.Inanimate,
            "unanim" => GrammarAnimacy.Unspecified,
            _ => GrammarAnimacy.None
        };

        return result != GrammarAnimacy.None;
    }

    private static bool TryParseAspect(string tag, out GrammarAspect result)
    {
        result = tag switch
        {
            "perf" => GrammarAspect.Perfective,
            "imperf" => GrammarAspect.Imperfective,
            _ => GrammarAspect.None
        };

        return result != GrammarAspect.None;
    }

    private static bool TryParseTense(string tag, out GrammarTense result)
    {
        result = tag switch
        {
            "past" => GrammarTense.Past,
            "pres" => GrammarTense.Present,
            "futr" => GrammarTense.Future,
            _ => GrammarTense.None
        };

        return result != GrammarTense.None;
    }

    private static bool TryParsePerson(string tag, out GrammarPerson result)
    {
        result = tag switch
        {
            "1" => GrammarPerson.First,
            "2" => GrammarPerson.Second,
            "3" => GrammarPerson.Third,
            _ => GrammarPerson.None
        };

        return result != GrammarPerson.None;
    }

    private static bool TryParseFeature(string tag, out GrammarFeatures result)
    {
        result = tag switch
        {
            "abbr" => GrammarFeatures.Abbreviation,
            "bad" => GrammarFeatures.Bad,
            "subst" => GrammarFeatures.Substandard,
            "rare" => GrammarFeatures.Rare,
            "coll" => GrammarFeatures.Colloquial,
            "arch" => GrammarFeatures.Archaic,
            "slang" => GrammarFeatures.Slang,
            "alt" => GrammarFeatures.Alternative,
            "vulg" => GrammarFeatures.Vulgar,
            "obsc" => GrammarFeatures.Obscene,
            "up92" => GrammarFeatures.Orthography92,
            "up19" => GrammarFeatures.Orthography19,
            "var" => GrammarFeatures.Variant,
            _ => GrammarFeatures.None
        };

        return result != GrammarFeatures.None;
    }
}
