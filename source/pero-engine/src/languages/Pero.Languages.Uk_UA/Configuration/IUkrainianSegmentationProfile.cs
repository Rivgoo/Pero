namespace Pero.Languages.Uk_UA.Configuration;

/// <summary>
/// Language-specific segmentation profile moved cleanly inside the Ukrainian Bounded Context.
/// </summary>
public interface IUkrainianSegmentationProfile
{
    IReadOnlySet<string> Terminators { get; }
    IReadOnlySet<string> ClosingQuotes { get; }
    IReadOnlySet<string> StructuralAbbreviations { get; }
    IReadOnlySet<string> TitleAbbreviations { get; }
    IReadOnlySet<string> UnitAbbreviations { get; }
    IReadOnlySet<string> CompoundTokens { get; }
}
