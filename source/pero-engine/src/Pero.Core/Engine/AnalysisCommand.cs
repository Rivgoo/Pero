using Pero.Core.Identity;

namespace Pero.Core.Engine;

public sealed record AnalysisCommand
{
    public AnalysisCommand(
        string text,
        LanguageCode language,
        AnalysisProfile? profile = null,
        bool collectTelemetry = false)
    {
        ArgumentNullException.ThrowIfNull(text);

        Text = text;
        Language = language;
        Profile = profile ?? AnalysisProfile.Default;
        CollectTelemetry = collectTelemetry;
    }

    public string Text { get; }
    public LanguageCode Language { get; }
    public AnalysisProfile Profile { get; }
    public bool CollectTelemetry { get; }
}
