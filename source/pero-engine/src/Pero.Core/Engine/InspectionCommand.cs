using Pero.Core.Identity;

namespace Pero.Core.Engine;

public sealed record InspectionCommand
{
    public InspectionCommand(
        string text,
        LanguageCode language,
        AnalysisProfile? profile = null)
    {
        ArgumentNullException.ThrowIfNull(text);

        Text = text;
        Language = language;
        Profile = profile ?? AnalysisProfile.Default;
    }

    public string Text { get; }
    public LanguageCode Language { get; }
    public AnalysisProfile Profile { get; }
}
