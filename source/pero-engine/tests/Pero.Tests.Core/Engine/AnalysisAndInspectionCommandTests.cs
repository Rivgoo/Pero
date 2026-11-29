using Pero.Core.Engine;
using Pero.Core.Identity;

namespace Pero.Tests.Core.Engine;

public sealed class AnalysisAndInspectionCommandTests
{
    [Fact]
    public void AnalysisCommand_AllowsEmptyText_UsesDefaultProfile_AndRejectsNullText()
    {
        var cmd = new AnalysisCommand(string.Empty, LanguageCode.UkUa);
        cmd.Text.Should().BeEmpty();
        cmd.Language.Should().Be(LanguageCode.UkUa);
        cmd.Profile.Should().BeSameAs(AnalysisProfile.Default);
        cmd.CollectTelemetry.Should().BeFalse();

        ((Action)(() => _ = new AnalysisCommand(null!, LanguageCode.UkUa)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("text");
    }

    [Fact]
    public void InspectionCommand_UsesDefaultProfile_AndRejectsNullText()
    {
        var cmd = new InspectionCommand("Текст", LanguageCode.UkUa);
        cmd.Text.Should().Be("Текст");
        cmd.Profile.Should().BeSameAs(AnalysisProfile.Default);

        ((Action)(() => _ = new InspectionCommand(null!, LanguageCode.UkUa)))
            .Should().ThrowExactly<ArgumentNullException>().WithParameterName("text");
    }
}
