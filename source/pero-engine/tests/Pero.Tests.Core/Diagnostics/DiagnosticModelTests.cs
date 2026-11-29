using Pero.Core.Diagnostics;
using Pero.Core.Identity;
using Pero.Core.Text;

namespace Pero.Tests.Core.Diagnostics;

public sealed class DiagnosticModelTests
{
    [Fact]
    public void Diagnostic_StoresAllPropertiesAndEnforcesGuards()
    {
        var ruleId = new RuleId("TEST_RULE");
        var span = new TextSpan(0, 4);
        SuggestedFix[] fixes = [SuggestedFix.Replace(span, "fixed")];
        var args = new Dictionary<string, string>(StringComparer.Ordinal) { ["word"] = "orig" };

        var diagnostic = new Diagnostic(
            ruleId,
            DiagnosticCategory.Spelling,
            DiagnosticSeverity.Error,
            span,
            "orig",
            fixes,
            args,
            0.95f,
            "TestAnalyzer");

        diagnostic.RuleId.Should().Be(ruleId);
        diagnostic.Category.Should().Be(DiagnosticCategory.Spelling);
        diagnostic.Severity.Should().Be(DiagnosticSeverity.Error);
        diagnostic.Span.Should().Be(span);
        diagnostic.OriginalText.Should().Be("orig");
        diagnostic.Fixes.Should().HaveCount(1);
        diagnostic.MessageArgs.Should().NotBeNull();
        diagnostic.MessageArgs!.Should().ContainKey("word");
        diagnostic.MessageArgs["word"].Should().Be("orig");
        diagnostic.Confidence.Should().Be(0.95f);
        diagnostic.SourceAnalyzer.Should().Be("TestAnalyzer");

        ((Action)(() => _ = new Diagnostic(ruleId, (DiagnosticCategory)99, DiagnosticSeverity.Info, span, "orig", fixes)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Diagnostic(ruleId, DiagnosticCategory.Style, (DiagnosticSeverity)99, span, "orig", fixes)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
        ((Action)(() => _ = new Diagnostic(ruleId, DiagnosticCategory.Style, DiagnosticSeverity.Info, span, null!, fixes)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => _ = new Diagnostic(ruleId, DiagnosticCategory.Style, DiagnosticSeverity.Info, span, "orig", null!)))
            .Should().ThrowExactly<ArgumentNullException>();
        ((Action)(() => _ = new Diagnostic(ruleId, DiagnosticCategory.Style, DiagnosticSeverity.Info, span, "orig", fixes, confidence: -0.01f)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void EngineWarning_ValidatesRequiredCodeAndMessage()
    {
        var warning = new EngineWarning("WARN_CODE", "Optional model missing", "TestComponent");
        warning.Code.Should().Be("WARN_CODE");
        warning.Message.Should().Be("Optional model missing");
        warning.Component.Should().Be("TestComponent");

        ((Action)(() => _ = new EngineWarning(" ", "msg"))).Should().ThrowExactly<ArgumentException>();
        ((Action)(() => _ = new EngineWarning("CODE", " "))).Should().ThrowExactly<ArgumentException>();
    }
}
