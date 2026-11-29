using System.Collections.Frozen;
using Pero.Core.Common.Guards;

namespace Pero.Languages.Uk_UA.Configuration;

public sealed class UkrainianSegmentationProfile : IUkrainianSegmentationProfile
{
    private UkrainianSegmentationProfile(
        FrozenSet<string> terminators,
        FrozenSet<string> closingQuotes,
        FrozenSet<string> structuralAbbreviations,
        FrozenSet<string> titleAbbreviations,
        FrozenSet<string> unitAbbreviations,
        FrozenSet<string> compoundTokens)
    {
        Terminators = terminators;
        ClosingQuotes = closingQuotes;
        StructuralAbbreviations = structuralAbbreviations;
        TitleAbbreviations = titleAbbreviations;
        UnitAbbreviations = unitAbbreviations;
        CompoundTokens = compoundTokens;
    }

    public IReadOnlySet<string> Terminators { get; }
    public IReadOnlySet<string> ClosingQuotes { get; }
    public IReadOnlySet<string> StructuralAbbreviations { get; }
    public IReadOnlySet<string> TitleAbbreviations { get; }
    public IReadOnlySet<string> UnitAbbreviations { get; }
    public IReadOnlySet<string> CompoundTokens { get; }

    internal static UkrainianSegmentationProfile FromDto(SegmentationAssetDto dto)
    {
        Guard.NotNull(dto);

        return new UkrainianSegmentationProfile(
            dto.Terminators.ToFrozenSet(StringComparer.Ordinal),
            dto.ClosingQuotes.ToFrozenSet(StringComparer.Ordinal),
            dto.StructuralAbbreviations.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.TitleAbbreviations.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.UnitAbbreviations.ToFrozenSet(StringComparer.OrdinalIgnoreCase),
            dto.CompoundTokens.ToFrozenSet(StringComparer.OrdinalIgnoreCase));
    }
}
