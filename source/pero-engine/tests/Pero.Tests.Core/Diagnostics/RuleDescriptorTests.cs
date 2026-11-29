using Pero.Core.Diagnostics;
using Pero.Core.Identity;

namespace Pero.Tests.Core.Diagnostics;

public sealed class RuleDescriptorTests
{
    [Fact]
    public void Constructor_AcceptsBoundaryPrioritiesZeroAndHundred_AndRejectsOutOfRange()
    {
        var id = new RuleId("R1");
        var tags = new HashSet<string>(StringComparer.Ordinal) { "typos" };

        var min = new RuleDescriptor(id, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 0, enabledByDefault: false, tags);
        var max = new RuleDescriptor(id, DiagnosticCategory.Artifact, DiagnosticSeverity.Error, AnalysisScope.Document, 100);

        min.ArbitrationPriority.Should().Be(0);
        min.EnabledByDefault.Should().BeFalse();
        min.Tags.Should().Contain("typos");
        max.ArbitrationPriority.Should().Be(100);
        max.EnabledByDefault.Should().BeTrue();

        ((Action)(() => _ = new RuleDescriptor(id, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, -1)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new RuleDescriptor(id, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 101)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new RuleDescriptor(id, DiagnosticCategory.Style, DiagnosticSeverity.Info, (AnalysisScope)99, 50)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
    }
}
