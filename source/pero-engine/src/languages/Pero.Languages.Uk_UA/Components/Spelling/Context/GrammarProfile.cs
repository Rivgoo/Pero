using Pero.Engine.Spelling.Ranking;
using Pero.Languages.Uk_UA.Components.Morphosyntax;
using Pero.Languages.Uk_UA.Models.Morphology;

namespace Pero.Languages.Uk_UA.Components.Spelling.Context;

/// <summary>
/// Rich morphosyntactic agreement target constraint combining bitmask subsets (preserving exact
/// syncretism such as Masc|Neut on oblique adjectives) with backward-compatible enum accessors.
/// </summary>
public sealed class UkrainianAgreementContext : IMorphologicalAgreementContext
{
    public static UkrainianAgreementContext Unconstrained { get; } = new();

    public UkrainianAgreementContext(
        PartOfSpeech? expectedPos = null,
        IReadOnlyList<GrammarCase>? expectedCases = null,
        GrammarGender? expectedGender = null,
        GrammarNumber? expectedNumber = null,
        GrammarPerson? expectedPerson = null,
        CaseMask expectedCaseMask = CaseMask.None,
        GenderMask expectedGenderMask = GenderMask.None,
        NumberMask expectedNumberMask = NumberMask.None,
        AnimacyMask expectedAnimacyMask = AnimacyMask.None,
        PersonMask expectedPersonMask = PersonMask.None,
        TenseMask expectedTenseMask = TenseMask.None,
        bool requiresInfinitive = false)
    {
        ExpectedPos = expectedPos;

        CaseMask resolvedCaseMask = expectedCaseMask != CaseMask.None
            ? expectedCaseMask
            : MorphBitmaskCodec.ToCaseMask(expectedCases);

        GenderMask resolvedGenderMask = expectedGenderMask != GenderMask.None
            ? expectedGenderMask
            : (expectedGender.HasValue ? MorphBitmaskCodec.ToGenderMask(expectedGender.Value) : GenderMask.None);

        NumberMask resolvedNumberMask = expectedNumberMask != NumberMask.None
            ? expectedNumberMask
            : (expectedNumber.HasValue ? MorphBitmaskCodec.ToNumberMask(expectedNumber.Value) : NumberMask.None);

        PersonMask resolvedPersonMask = expectedPersonMask != PersonMask.None
            ? expectedPersonMask
            : (expectedPerson.HasValue ? MorphBitmaskCodec.ToPersonMask(expectedPerson.Value) : PersonMask.None);

        ExpectedCaseMask = resolvedCaseMask;
        ExpectedGenderMask = resolvedGenderMask;
        ExpectedNumberMask = resolvedNumberMask;
        ExpectedAnimacyMask = expectedAnimacyMask;
        ExpectedPersonMask = resolvedPersonMask;
        ExpectedTenseMask = expectedTenseMask;
        RequiresInfinitive = requiresInfinitive;

        ExpectedCases = expectedCases ?? (resolvedCaseMask != CaseMask.None ? MorphBitmaskCodec.FromCaseMask(resolvedCaseMask) : null);
        ExpectedGender = expectedGender ?? MorphBitmaskCodec.ToSingleGender(resolvedGenderMask);
        ExpectedNumber = expectedNumber ?? MorphBitmaskCodec.ToSingleNumber(resolvedNumberMask);
        ExpectedPerson = expectedPerson ?? MorphBitmaskCodec.ToSinglePerson(resolvedPersonMask);
    }

    public PartOfSpeech? ExpectedPos { get; }
    public IReadOnlyList<GrammarCase>? ExpectedCases { get; }
    public GrammarGender? ExpectedGender { get; }
    public GrammarNumber? ExpectedNumber { get; }
    public GrammarPerson? ExpectedPerson { get; }

    public CaseMask ExpectedCaseMask { get; }
    public GenderMask ExpectedGenderMask { get; }
    public NumberMask ExpectedNumberMask { get; }
    public AnimacyMask ExpectedAnimacyMask { get; }
    public PersonMask ExpectedPersonMask { get; }
    public TenseMask ExpectedTenseMask { get; }
    public bool RequiresInfinitive { get; }

    public bool IsUnconstrained =>
        !ExpectedPos.HasValue &&
        ExpectedCaseMask == CaseMask.None &&
        ExpectedGenderMask == GenderMask.None &&
        ExpectedNumberMask == NumberMask.None &&
        ExpectedAnimacyMask == AnimacyMask.None &&
        ExpectedPersonMask == PersonMask.None &&
        ExpectedTenseMask == TenseMask.None &&
        !RequiresInfinitive;
}
