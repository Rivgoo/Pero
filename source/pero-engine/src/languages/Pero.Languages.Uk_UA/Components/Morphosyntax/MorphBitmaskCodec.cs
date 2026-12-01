using System.Numerics;
using System.Runtime.CompilerServices;
using Pero.Languages.Uk_UA.Configuration;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Morphosyntax;

[Flags]
public enum CaseMask : ushort
{
    None = 0,
    Nominative = 1 << 0,
    Genitive = 1 << 1,
    Dative = 1 << 2,
    Accusative = 1 << 3,
    Instrumental = 1 << 4,
    Locative = 1 << 5,
    Vocative = 1 << 6,
    AllInflected = Nominative | Genitive | Dative | Accusative | Instrumental | Locative | Vocative,
    Oblique = Genitive | Dative | Instrumental | Locative
}

[Flags]
public enum GenderMask : byte
{
    None = 0,
    Masculine = 1 << 0,
    Feminine = 1 << 1,
    Neuter = 1 << 2,
    All = Masculine | Feminine | Neuter
}

[Flags]
public enum NumberMask : byte
{
    None = 0,
    Singular = 1 << 0,
    Plural = 1 << 1,
    All = Singular | Plural
}

[Flags]
public enum AnimacyMask : byte
{
    None = 0,
    Animate = 1 << 0,
    Inanimate = 1 << 1,
    Unspecified = 1 << 2,
    All = Animate | Inanimate | Unspecified
}

[Flags]
public enum TenseMask : byte
{
    None = 0,
    Past = 1 << 0,
    Present = 1 << 1,
    Future = 1 << 2,
    All = Past | Present | Future
}

[Flags]
public enum PersonMask : byte
{
    None = 0,
    First = 1 << 0,
    Second = 1 << 1,
    Third = 1 << 2,
    All = First | Second | Third
}

/// <summary>
/// Allocation-free 32-bit packed representation of a single <see cref="UkMorphologyTag"/>.
/// Bit layout (32 bits exact):
///   [0..3]   PartOfSpeech (4 bits: 0..15)
///   [4..10]  CaseMask     (7 bits: Nominative..Vocative; Uninflected sets all 7 + bit 25)
///   [11..13] GenderMask   (3 bits: Masculine, Feminine, Neuter)
///   [14..15] NumberMask   (2 bits: Singular, Plural)
///   [16..18] AnimacyMask  (3 bits: Animate, Inanimate, Unspecified)
///   [19..21] TenseMask    (3 bits: Past, Present, Future)
///   [22..24] PersonMask   (3 bits: First, Second, Third)
///   [25]     IsUninflected
///   [26]     IsInfinitive
///   [27]     IsBadOrVulgar
///   [28]     IsNonStandard (Archaic | Substandard | Slang)
///   [29]     IsRareOrAlt   (Rare | Colloquial | Alternative | Variant)
///   [30]     IsAbbreviation
///   [31]     IsOrthography92
/// </summary>
public readonly record struct PackedUkTag(uint RawBits)
{
    internal const int CaseShift = 4;
    internal const int GenderShift = 11;
    internal const int NumberShift = 14;
    internal const int AnimacyShift = 16;
    internal const int TenseShift = 19;
    internal const int PersonShift = 22;

    internal const uint UninflectedBit = 1u << 25;
    internal const uint InfinitiveBit = 1u << 26;
    internal const uint BadOrVulgarBit = 1u << 27;
    internal const uint NonStandardBit = 1u << 28;
    internal const uint RareOrAltBit = 1u << 29;
    internal const uint AbbreviationBit = 1u << 30;
    internal const uint Orthography92Bit = 1u << 31;

    public PartOfSpeech Pos => (PartOfSpeech)(RawBits & 0x0Fu);
    public CaseMask Cases => (CaseMask)((RawBits >> CaseShift) & 0x7Fu);
    public GenderMask Gender => (GenderMask)((RawBits >> GenderShift) & 0x07u);
    public NumberMask Number => (NumberMask)((RawBits >> NumberShift) & 0x03u);
    public AnimacyMask Animacy => (AnimacyMask)((RawBits >> AnimacyShift) & 0x07u);
    public TenseMask Tense => (TenseMask)((RawBits >> TenseShift) & 0x07u);
    public PersonMask Person => (PersonMask)((RawBits >> PersonShift) & 0x07u);

    public bool IsUninflected => (RawBits & UninflectedBit) != 0u;
    public bool IsInfinitive => (RawBits & InfinitiveBit) != 0u;
    public bool IsBadOrVulgar => (RawBits & BadOrVulgarBit) != 0u;
    public bool IsNonStandard => (RawBits & NonStandardBit) != 0u;
    public bool IsRareOrAlt => (RawBits & RareOrAltBit) != 0u;
    public bool IsAbbreviation => (RawBits & AbbreviationBit) != 0u;
    public bool IsOrthography92 => (RawBits & Orthography92Bit) != 0u;
    public bool IsFiniteVerb => Pos == PartOfSpeech.Verb && Tense != TenseMask.None;
}

/// <summary>
/// Stateless O(1) bitmask encoder and morphosyntactic unification algebra for Ukrainian.
/// </summary>
public static class MorphBitmaskCodec
{
    private const GrammarFeatures BadFeatures =
        GrammarFeatures.Bad | GrammarFeatures.Vulgar | GrammarFeatures.Obscene;

    private const GrammarFeatures NonStandardFeatures =
        GrammarFeatures.Archaic | GrammarFeatures.Substandard | GrammarFeatures.Slang;

    private const GrammarFeatures RareOrAltFeatures =
        GrammarFeatures.Rare | GrammarFeatures.Colloquial | GrammarFeatures.Alternative | GrammarFeatures.Variant;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PackedUkTag Pack(UkMorphologyTag tag)
    {
        ArgumentNullException.ThrowIfNull(tag);

        uint bits = (uint)tag.PartOfSpeech & 0x0Fu;

        if (tag.Case == GrammarCase.Uninflected)
        {
            bits |= ((uint)CaseMask.AllInflected) << PackedUkTag.CaseShift;
            bits |= PackedUkTag.UninflectedBit;
        }
        else if (tag.Case == GrammarCase.PluraliaTantum)
        {
            bits |= ((uint)CaseMask.AllInflected) << PackedUkTag.CaseShift;
        }
        else if (tag.Case != GrammarCase.None)
        {
            bits |= ((uint)ToCaseMask(tag.Case)) << PackedUkTag.CaseShift;
        }

        if (tag.Gender != GrammarGender.None)
            bits |= ((uint)ToGenderMask(tag.Gender)) << PackedUkTag.GenderShift;

        if (tag.Number != GrammarNumber.None)
            bits |= ((uint)ToNumberMask(tag.Number)) << PackedUkTag.NumberShift;

        if (tag.Animacy != GrammarAnimacy.None)
            bits |= ((uint)ToAnimacyMask(tag.Animacy)) << PackedUkTag.AnimacyShift;

        if (tag.Tense != GrammarTense.None)
            bits |= ((uint)ToTenseMask(tag.Tense)) << PackedUkTag.TenseShift;

        if (tag.Person != GrammarPerson.None)
            bits |= ((uint)ToPersonMask(tag.Person)) << PackedUkTag.PersonShift;

        if (tag.PartOfSpeech == PartOfSpeech.Verb &&
            tag.Tense == GrammarTense.None &&
            tag.Person == GrammarPerson.None &&
            tag.Gender == GrammarGender.None &&
            tag.Number == GrammarNumber.None)
        {
            bits |= PackedUkTag.InfinitiveBit;
        }

        GrammarFeatures f = tag.Features;
        if ((f & BadFeatures) != 0)
            bits |= PackedUkTag.BadOrVulgarBit;
        if ((f & NonStandardFeatures) != 0)
            bits |= PackedUkTag.NonStandardBit;
        if ((f & RareOrAltFeatures) != 0)
            bits |= PackedUkTag.RareOrAltBit;
        if ((f & GrammarFeatures.Abbreviation) != 0)
            bits |= PackedUkTag.AbbreviationBit;
        if ((f & GrammarFeatures.Orthography92) != 0)
            bits |= PackedUkTag.Orthography92Bit;

        return new PackedUkTag(bits);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CaseMask ToCaseMask(GrammarCase grammarCase) =>
        grammarCase switch
        {
            GrammarCase.Nominative => CaseMask.Nominative,
            GrammarCase.Genitive => CaseMask.Genitive,
            GrammarCase.Dative => CaseMask.Dative,
            GrammarCase.Accusative => CaseMask.Accusative,
            GrammarCase.Instrumental => CaseMask.Instrumental,
            GrammarCase.Locative => CaseMask.Locative,
            GrammarCase.Vocative => CaseMask.Vocative,
            GrammarCase.Uninflected => CaseMask.AllInflected,
            GrammarCase.PluraliaTantum => CaseMask.AllInflected,
            _ => CaseMask.None
        };

    public static CaseMask ToCaseMask(IReadOnlyList<GrammarCase>? cases)
    {
        if (cases is null || cases.Count == 0)
            return CaseMask.None;

        CaseMask mask = CaseMask.None;
        for (int i = 0; i < cases.Count; i++)
            mask |= ToCaseMask(cases[i]);

        return mask;
    }

    public static GrammarCase[] FromCaseMask(CaseMask mask)
    {
        if (mask == CaseMask.None)
            return [];

        int count = BitOperations.PopCount((uint)(mask & CaseMask.AllInflected));
        var result = new GrammarCase[count];
        int idx = 0;

        if ((mask & CaseMask.Nominative) != 0)
            result[idx++] = GrammarCase.Nominative;
        if ((mask & CaseMask.Genitive) != 0)
            result[idx++] = GrammarCase.Genitive;
        if ((mask & CaseMask.Dative) != 0)
            result[idx++] = GrammarCase.Dative;
        if ((mask & CaseMask.Accusative) != 0)
            result[idx++] = GrammarCase.Accusative;
        if ((mask & CaseMask.Instrumental) != 0)
            result[idx++] = GrammarCase.Instrumental;
        if ((mask & CaseMask.Locative) != 0)
            result[idx++] = GrammarCase.Locative;
        if ((mask & CaseMask.Vocative) != 0)
            result[idx] = GrammarCase.Vocative;

        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GenderMask ToGenderMask(GrammarGender gender) =>
        gender switch
        {
            GrammarGender.Masculine => GenderMask.Masculine,
            GrammarGender.Feminine => GenderMask.Feminine,
            GrammarGender.Neuter => GenderMask.Neuter,
            _ => GenderMask.None
        };

    public static GenderMask ToGenderMask(IReadOnlyList<GrammarGender>? genders)
    {
        if (genders is null || genders.Count == 0)
            return GenderMask.None;

        GenderMask mask = GenderMask.None;
        for (int i = 0; i < genders.Count; i++)
            mask |= ToGenderMask(genders[i]);

        return mask;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GrammarGender? ToSingleGender(GenderMask mask) =>
        mask switch
        {
            GenderMask.Masculine => GrammarGender.Masculine,
            GenderMask.Feminine => GrammarGender.Feminine,
            GenderMask.Neuter => GrammarGender.Neuter,
            _ => null
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static NumberMask ToNumberMask(GrammarNumber number) =>
        number switch
        {
            GrammarNumber.Singular => NumberMask.Singular,
            GrammarNumber.Plural => NumberMask.Plural,
            _ => NumberMask.None
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GrammarNumber? ToSingleNumber(NumberMask mask) =>
        mask switch
        {
            NumberMask.Singular => GrammarNumber.Singular,
            NumberMask.Plural => GrammarNumber.Plural,
            _ => null
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static AnimacyMask ToAnimacyMask(GrammarAnimacy animacy) =>
        animacy switch
        {
            GrammarAnimacy.Animate => AnimacyMask.Animate,
            GrammarAnimacy.Inanimate => AnimacyMask.Inanimate,
            GrammarAnimacy.Unspecified => AnimacyMask.Unspecified,
            _ => AnimacyMask.None
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static TenseMask ToTenseMask(GrammarTense tense) =>
        tense switch
        {
            GrammarTense.Past => TenseMask.Past,
            GrammarTense.Present => TenseMask.Present,
            GrammarTense.Future => TenseMask.Future,
            _ => TenseMask.None
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static PersonMask ToPersonMask(GrammarPerson person) =>
        person switch
        {
            GrammarPerson.First => PersonMask.First,
            GrammarPerson.Second => PersonMask.Second,
            GrammarPerson.Third => PersonMask.Third,
            _ => PersonMask.None
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GrammarPerson? ToSinglePerson(PersonMask mask) =>
        mask switch
        {
            PersonMask.First => GrammarPerson.First,
            PersonMask.Second => GrammarPerson.Second,
            PersonMask.Third => GrammarPerson.Third,
            _ => null
        };

    /// <summary>
    /// Evaluates Relation R1 (Prepositional Government): whether a nominal tag satisfies
    /// the preposition's allowed grammatical case mask. Uninflected nouns act as wildcards.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool UnifyPrepositionCase(PackedUkTag nominal, CaseMask allowedCases)
    {
        if (allowedCases == CaseMask.None || nominal.IsUninflected || nominal.Cases == CaseMask.None)
            return true;

        return (nominal.Cases & allowedCases) != CaseMask.None;
    }

    /// <summary>
    /// Evaluates Relation R2 (Attributive Concord): O(1) bitwise unification of Case, Number,
    /// Singular Gender (Ukrainian plural neutralizes gender), and Accusative Animacy
    /// (Masculine Singular &amp; Plural, treating Unspecified animacy as compatible with both).
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool UnifyAdjectiveNoun(PackedUkTag adj, PackedUkTag noun)
    {
        if (noun.IsUninflected)
            return true;

        CaseMask adjCases = adj.Cases;
        CaseMask nounCases = noun.Cases;
        if (adjCases != CaseMask.None && nounCases != CaseMask.None && (adjCases & nounCases) == CaseMask.None)
            return false;

        NumberMask adjNum = adj.Number;
        NumberMask nounNum = noun.Number;
        if (adjNum != NumberMask.None && nounNum != NumberMask.None && (adjNum & nounNum) == NumberMask.None)
            return false;

        bool isPlural = nounNum == NumberMask.Plural || adjNum == NumberMask.Plural;
        if (!isPlural)
        {
            GenderMask adjGen = adj.Gender;
            GenderMask nounGen = noun.Gender;
            if (adjGen != GenderMask.None && nounGen != GenderMask.None && (adjGen & nounGen) == GenderMask.None)
                return false;
        }

        CaseMask sharedCases = adjCases != CaseMask.None && nounCases != CaseMask.None
            ? adjCases & nounCases
            : adjCases | nounCases;

        if (sharedCases == CaseMask.Accusative)
        {
            bool animacyApplies = isPlural || (noun.Gender & GenderMask.Masculine) != GenderMask.None;
            if (animacyApplies && !AnimacyMatches(adj.Animacy, noun.Animacy))
                return false;
        }

        return true;
    }

    /// <summary>
    /// Evaluates Relation R3 (Quantificational / Numeral Government) on Case, Number, and optional Gender.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool UnifyNumeralNoun(
        PackedUkTag noun,
        CaseMask expectedCases,
        NumberMask expectedNumber,
        GenderMask allowedGenders = GenderMask.None,
        GenderMask resolvedNounLemmaGender = GenderMask.None)
    {
        if (noun.IsUninflected)
            return true;

        if (expectedCases != CaseMask.None && noun.Cases != CaseMask.None && (noun.Cases & expectedCases) == CaseMask.None)
            return false;

        if (expectedNumber != NumberMask.None && noun.Number != NumberMask.None && (noun.Number & expectedNumber) == NumberMask.None)
            return false;

        if (allowedGenders != GenderMask.None)
        {
            GenderMask effectiveGender = noun.Gender != GenderMask.None ? noun.Gender : resolvedNounLemmaGender;
            if (effectiveGender != GenderMask.None && (effectiveGender & allowedGenders) == GenderMask.None)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Evaluates Relation R4 (Subject-Verb Concord) across Number, Past Singular Gender, and Present/Future Person.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool UnifySubjectVerb(
        PackedUkTag subject,
        PackedUkTag verb,
        PronounSubjectInfo? pronounInfo = null)
    {
        if (!verb.IsFiniteVerb)
            return false;

        if (pronounInfo is not null)
        {
            NumberMask pronNum = ToNumberMask(pronounInfo.Number);
            if (pronNum != NumberMask.None && verb.Number != NumberMask.None && (pronNum & verb.Number) == NumberMask.None)
                return false;

            if (verb.Tense == TenseMask.Past)
            {
                if (pronounInfo.Number == GrammarNumber.Singular && verb.Gender != GenderMask.None)
                {
                    if (pronounInfo.Gender != GrammarGender.None)
                    {
                        GenderMask pronGen = ToGenderMask(pronounInfo.Gender);
                        if ((pronGen & verb.Gender) == GenderMask.None)
                            return false;
                    }
                    else if (verb.Gender == GenderMask.Neuter)
                    {
                        // "я" / "ти" in past tense accept Masculine or Feminine, not Neuter
                        return false;
                    }
                }

                return true;
            }

            PersonMask pronPerson = ToPersonMask(pronounInfo.Person);
            if (pronPerson != PersonMask.None && verb.Person != PersonMask.None && (pronPerson & verb.Person) == PersonMask.None)
                return false;

            return true;
        }

        if (!subject.IsUninflected &&
            subject.Number != NumberMask.None &&
            verb.Number != NumberMask.None &&
            (subject.Number & verb.Number) == NumberMask.None)
        {
            return false;
        }

        if (verb.Tense == TenseMask.Past)
        {
            if (subject.Number == NumberMask.Singular &&
                !subject.IsUninflected &&
                subject.Gender != GenderMask.None &&
                verb.Gender != GenderMask.None &&
                (subject.Gender & verb.Gender) == GenderMask.None)
            {
                return false;
            }

            return true;
        }

        // Noun subjects are always grammatically 3rd person in Present / Future tense
        if (verb.Person != PersonMask.None && (verb.Person & PersonMask.Third) == PersonMask.None)
            return false;

        return true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool AnimacyMatches(AnimacyMask left, AnimacyMask right)
    {
        if (left == AnimacyMask.None || right == AnimacyMask.None)
            return true;

        if ((left & AnimacyMask.Unspecified) != AnimacyMask.None ||
            (right & AnimacyMask.Unspecified) != AnimacyMask.None)
        {
            return true;
        }

        return (left & right) != AnimacyMask.None;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsStandardInfinitiveForm(ReadOnlySpan<char> normalizedWord) =>
        normalizedWord.EndsWith("ти".AsSpan(), StringComparison.Ordinal) ||
        normalizedWord.EndsWith("тися".AsSpan(), StringComparison.Ordinal) ||
        normalizedWord.EndsWith("тись".AsSpan(), StringComparison.Ordinal);

    /// <summary>
    /// Returns a deterministic lexical quality tier where 0 = standard modern Ukrainian
    /// and higher tiers represent orthography-1992, rare/colloquial, archaic/substandard, or bad forms.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte ComputeQualityTier(PackedUkTag tag)
    {
        if (tag.IsBadOrVulgar)
            return 4;
        if (tag.IsNonStandard)
            return 3;
        if (tag.IsRareOrAlt)
            return 2;
        if (tag.IsOrthography92)
            return 1;

        return 0;
    }
}
