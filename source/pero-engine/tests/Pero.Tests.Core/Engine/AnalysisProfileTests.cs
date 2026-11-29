using Pero.Core.Diagnostics;
using Pero.Core.Engine;
using Pero.Core.Identity;

namespace Pero.Tests.Core.Engine;

public sealed class AnalysisProfileTests
{
    private static readonly RuleId _ruleA = new("RULE_A");
    private static readonly RuleId _ruleB = new("RULE_B");
    private static readonly RuleId _ruleOptIn = new("RULE_OPT_IN");

    [Fact]
    public void IsRuleEnabled_FollowsStrictPrecedenceHierarchy()
    {
        var descA = new RuleDescriptor(_ruleA, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 25);
        var descB = new RuleDescriptor(_ruleB, DiagnosticCategory.Typography, DiagnosticSeverity.Warning, AnalysisScope.Sentence, 25);
        var descOptIn = new RuleDescriptor(_ruleOptIn, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 10, enabledByDefault: false);

        var profile = new AnalysisProfile(
            disabledRules: new HashSet<RuleId> { _ruleA },
            enabledRules: new HashSet<RuleId> { _ruleA, _ruleOptIn },
            disabledCategories: new HashSet<DiagnosticCategory> { DiagnosticCategory.Typography, DiagnosticCategory.Style });

        // DisabledRules overrides EnabledRules
        profile.IsRuleEnabled(descA).Should().BeFalse();

        // EnabledRules overrides DisabledCategories and EnabledByDefault=false
        profile.IsRuleEnabled(descOptIn).Should().BeTrue();

        // DisabledCategories suppresses rules not explicitly in EnabledRules
        profile.IsRuleEnabled(descB).Should().BeFalse();

        // Default profile respects EnabledByDefault
        AnalysisProfile.Default.IsRuleEnabled(descA).Should().BeTrue();
        AnalysisProfile.Default.IsRuleEnabled(descOptIn).Should().BeFalse();
    }

    [Fact]
    public void ResolveSeverity_AppliesOverridesAndFallsBackToDefault()
    {
        var descA = new RuleDescriptor(_ruleA, DiagnosticCategory.Style, DiagnosticSeverity.Info, AnalysisScope.Sentence, 10);
        var descB = new RuleDescriptor(_ruleB, DiagnosticCategory.Spelling, DiagnosticSeverity.Error, AnalysisScope.Document, 45);

        var profile = new AnalysisProfile(
            severityOverrides: new Dictionary<RuleId, DiagnosticSeverity>
            {
                [_ruleA] = DiagnosticSeverity.Error
            });

        profile.ResolveSeverity(descA).Should().Be(DiagnosticSeverity.Error);
        profile.ResolveSeverity(descB).Should().Be(DiagnosticSeverity.Error);
    }

    [Fact]
    public void GetLanguageOption_AndValidationGuards_BehaveAsContracted()
    {
        var profile = new AnalysisProfile(
            languageOptions: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["orthography"] = "up2019"
            },
            maxSuggestionsPerDiagnostic: 3);

        profile.MaxSuggestionsPerDiagnostic.Should().Be(3);
        profile.GetLanguageOption("orthography").Should().Be("up2019");
        profile.GetLanguageOption("missing").Should().BeNull();
        AnalysisProfile.Default.GetLanguageOption("orthography").Should().BeNull();

        ((Action)(() => profile.GetLanguageOption(" ")))
            .Should().ThrowExactly<ArgumentException>().WithParameterName("key");
        ((Action)(() => _ = new AnalysisProfile(maxSuggestionsPerDiagnostic: 0)))
            .Should().ThrowExactly<ArgumentOutOfRangeException>().WithParameterName("maxSuggestionsPerDiagnostic");
    }
}
