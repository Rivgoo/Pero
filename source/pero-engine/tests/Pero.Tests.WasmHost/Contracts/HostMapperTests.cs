using System.Globalization;
using Pero.Core.Common.Errors;
using Pero.Core.Common.Results;
using Pero.Core.Diagnostics;
using Pero.Core.Document;
using Pero.Core.Engine;
using Pero.Core.Identity;
using Pero.Core.Languages;
using Pero.Core.Lexicon;
using Pero.Core.Morphology;
using Pero.Core.Observability;
using Pero.Core.Text;
using Pero.Host.Json.Contracts;
using Pero.Languages.Uk_UA.Models.Morphology;
using Pero.Testing.Shared.Assertions;
using Pero.Testing.Shared.Builders;

namespace Pero.Tests.WasmHost.Contracts;

public sealed class HostMapperTests
{
    private static readonly string[] _disabledRulesInput = ["  ", "UK_UA_CASE_MIXED"];
    private static readonly string[] _disabledCategoriesInput = ["Style", "Punctuation"];
    private static readonly string[] _sessionIgnoredInput = [" ", "Docker"];

    [Fact]
    public void BuildAnalysisProfile_ValidAndInvalidInputs_ValidateStrictlyIncludingNumericEnums()
    {
        var severityOverrides = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["  "] = "Error",
            ["UK_UA_SPELLING_ERROR"] = "Warning"
        };
        var languageOptions = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["enableDeepFuzzy"] = "false"
        };

        AnalysisProfile valid = HostMapper.BuildAnalysisProfile(
            _disabledRulesInput,
            _disabledCategoriesInput,
            severityOverrides,
            _sessionIgnoredInput,
            languageOptions,
            maxSuggestions: 12).AssertSuccess();

        valid.DisabledRules.Should().ContainSingle().Which.Should().Be(new RuleId("UK_UA_CASE_MIXED"));
        valid.DisabledCategories.Should().BeEquivalentTo([DiagnosticCategory.Style, DiagnosticCategory.Punctuation]);
        valid.SeverityOverrides![new RuleId("UK_UA_SPELLING_ERROR")].Should().Be(DiagnosticSeverity.Warning);
        valid.SessionIgnoredWords.Should().Contain("Docker");
        valid.GetLanguageOption("enableDeepFuzzy").Should().Be("false");
        valid.MaxSuggestionsPerDiagnostic.Should().Be(12);

        // Reject invalid and numeric category strings
        HostMapper.BuildAnalysisProfile(null, ["NoSuchCategory"], null, null, null, null)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidCategory");
        HostMapper.BuildAnalysisProfile(null, ["999"], null, null, null, null)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidCategory");
        HostMapper.BuildAnalysisProfile(null, ["None"], null, null, null, null)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidCategory");

        // Reject invalid and numeric severity strings
        HostMapper.BuildAnalysisProfile(null, null, new Dictionary<string, string> { ["R1"] = "Critical" }, null, null, null)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidSeverity");
        HostMapper.BuildAnalysisProfile(null, null, new Dictionary<string, string> { ["R1"] = "42" }, null, null, null)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidSeverity");

        // Reject out-of-range maxSuggestions
        HostMapper.BuildAnalysisProfile(null, null, null, null, null, maxSuggestions: 0)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidMaxSuggestions");
        HostMapper.BuildAnalysisProfile(null, null, null, null, null, maxSuggestions: 21)
            .AssertFailure(ErrorType.Validation, "Profile.InvalidMaxSuggestions");
    }

    [Fact]
    public void MapError_FormatsParametersWithInvariantCultureRegardlessOfThreadCulture()
    {
        CultureInfo previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("uk-UA");
            Error err = Error.Format(
                "Sample.Error",
                "Formatted error",
                new Dictionary<string, object>(StringComparer.Ordinal)
                {
                    ["doubleVal"] = 12.75d,
                    ["intVal"] = 42,
                    ["strVal"] = "abc"
                });

            HostErrorDto dto = HostMapper.MapError(err);

            dto.Code.Should().Be("Sample.Error");
            dto.ErrorType.Should().Be("Format");
            dto.Parameters.Should().NotBeNull();
            dto.Parameters!["doubleVal"].Should().Be("12.75");
            dto.Parameters["intVal"].Should().Be("42");
            dto.Parameters["strVal"].Should().Be("abc");
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void MapReportsAndMorphology_MapUkAndFallbackTagsCapabilitiesTraitsAndTracesAccurately()
    {
        var ruleId = new RuleId("UK_UA_TEST");
        var rule = new RuleDescriptor(
            ruleId,
            DiagnosticCategory.Grammar,
            DiagnosticSeverity.Warning,
            AnalysisScope.Paragraph,
            55,
            true,
            new HashSet<string>(StringComparer.Ordinal) { "morph" });

        var metadata = new LanguageMetadata(
            LanguageCode.UkUa,
            "Українська",
            LanguageCapabilities.SpellCheck | LanguageCapabilities.GrammarAndStyle | LanguageCapabilities.Morphology | LanguageCapabilities.ParadigmGeneration | LanguageCapabilities.NgramContextRanking | LanguageCapabilities.UserLexicon,
            new LexiconMetadata(LanguageCode.UkUa, 100u, 20u, 2),
            500L,
            250L,
            [rule]);

        HostLanguageMetadataDto metaDto = HostMapper.MapLanguageMetadata(metadata);
        metaDto.Capabilities.Should().BeEquivalentTo([
            "SpellCheck",
            "GrammarAndStyle",
            "Morphology",
            "ParadigmGeneration",
            "NgramContextRanking",
            "UserLexicon"
        ]);
        metaDto.Rules.Should().ContainSingle().Which.Tags.Should().Equal("morph");

        var span = new TextSpan(0, 4);
        var diag = new Diagnostic(ruleId, DiagnosticCategory.Grammar, DiagnosticSeverity.Warning, span, "тест", [SuggestedFix.Replace(span, "тесту")]);
        var stats = new DocumentStatistics(4, 4, 1, 1, 1, 1);
        var warning = new EngineWarning("W1", "Msg", "Comp");
        var telemetry = new TelemetrySnapshot(
            new Dictionary<string, double> { ["Stage.Lexing"] = 0.5d },
            new Dictionary<string, long> { ["Words"] = 1L });

        var analysisReport = new AnalysisReport([diag], stats, [warning], telemetry);
        HostAnalyzeResponseDto analyzeDto = HostMapper.MapAnalysisReport("req-a", analysisReport, 2.5d);
        analyzeDto.IsSuccess.Should().BeTrue();
        analyzeDto.Diagnostics.Should().ContainSingle();
        analyzeDto.Warnings.Should().ContainSingle();
        analyzeDto.Telemetry.Should().NotBeNull();

        var token = new Token(
            "М'яч",
            "м'яч",
            TokenKind.Word,
            span,
            0,
            0,
            EntityKind.None,
            TokenTraits.StartsUpper | TokenTraits.ContainsCyrillic | TokenTraits.ContainsApostrophe);
        var sentence = new Sentence(0, 0, [token], 0, 1);
        var paragraph = new Paragraph(0, [sentence], 0, 1, [token], 0, 1);

        var ukVerbTag = new UkMorphologyTag(
            PartOfSpeech.Verb,
            GrammarCase.None,
            GrammarGender.None,
            GrammarNumber.Singular,
            GrammarAnimacy.None,
            GrammarAspect.Imperfective,
            GrammarTense.Present,
            GrammarPerson.First,
            GrammarFeatures.Orthography19 | GrammarFeatures.Rare);

        var fallbackTag = new SyntheticMorphologyTag("noun", "custom");

        var inspectReport = new InspectionReport(
            analysisReport,
            "М'яч",
            false,
            [new OffsetAnchor(0, 1, 4, 5)],
            [new TextFragment("М'яч", FragmentKind.Prose, span)],
            [paragraph],
            [new InspectedTokenMorphology(0, new MorphologicalEntry("м'яч", ukVerbTag), [new MorphologicalEntry("м'яч", fallbackTag)])],
            [new SuppressedDiagnostic(diag, ruleId)],
            [new SpellCheckTrace("Првит", span, false, false, [new ScoredCandidateTrace("Привіт", 0.1f, 0.2f, 0.3f, 0.4f, 0.5f, 0.6f, 0.7f, 0.8f)])]);

        HostInspectResponseDto inspectDto = HostMapper.MapInspectionReport("req-i", inspectReport, 4.0d);
        inspectDto.SourceMapIsIdentity.Should().BeFalse();
        inspectDto.SourceMapAnchors.Should().ContainSingle();
        inspectDto.Paragraphs![0].Sentences[0].Tokens[0].Traits.Should().Contain(["StartsUpper", "ContainsCyrillic", "ContainsApostrophe"]);
        inspectDto.TokenMorphology![0].Resolved!.Summary.Should().Contain("Verb").And.Contain("Orthography19");
        inspectDto.TokenMorphology[0].Candidates[0].Summary.Should().Be(nameof(SyntheticMorphologyTag));

        var paradigmReport = new ParadigmReport(
            LanguageCode.UkUa,
            "читати",
            [
                new ParadigmFormEntry("читаю", ukVerbTag),
                new ParadigmFormEntry("читає", fallbackTag)
            ]);
        HostParadigmDto paradigmDto = HostMapper.MapParadigm(paradigmReport);
        paradigmDto.Forms[0].PartOfSpeech.Should().Be("Verb");
        paradigmDto.Forms[0].Aspect.Should().Be("Imperfective");
        paradigmDto.Forms[0].Tense.Should().Be("Present");
        paradigmDto.Forms[0].Person.Should().Be("First");
        paradigmDto.Forms[1].Summary.Should().Be(nameof(SyntheticMorphologyTag));

        HostMapper.MapWarnings([]).Should().BeEmpty();
        HostMapper.MapMorphologyEntries([]).Should().BeEmpty();
    }
}
